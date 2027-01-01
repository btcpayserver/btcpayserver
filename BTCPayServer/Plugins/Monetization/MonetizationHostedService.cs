#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Data;
using BTCPayServer.Data.Subscriptions;
using BTCPayServer.Events;
using BTCPayServer.HostedServices;
using BTCPayServer.Logging;
using BTCPayServer.Plugins.Subscriptions;
using BTCPayServer.Services;
using Dapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NBitcoin;

namespace BTCPayServer.Plugins.Monetization;

public class MonetizationHostedService(
    ApplicationDbContextFactory dbContextFactory,
    EventAggregator eventAggregator,
    SettingsRepository settingsRepository,
    UserService userService,
    BTCPayServerSecurityStampValidator.SecurityStampInvalidator securityStampInvalidator,
    ISettingsAccessor<MonetizationSettings> monetizationSettingsAccessor,
    IServiceScopeFactory serviceScopeFactory,
    SubscriptionHostedService subsService,
    Logs logger) : EventHostedServiceBase(eventAggregator, logger)
{
    public class MonetizationAccessUpdated((string UserId, bool Restricted)[] updated)
    {
        public (string UserId, bool Restricted)[] Updated { get; } = updated;
    }

    protected override void SubscribeToEvents()
    {
        this.Subscribe<SubscriptionEvent.NewSubscriber>();
        this.Subscribe<SubscriptionEvent.SubscriberActivated>();
        this.Subscribe<SubscriptionEvent.SubscriberDisabled>();
        this.Subscribe<SubscriptionEvent.PlanUpdated>();
        this.Subscribe<SubscriptionEvent.PlanStarted>();
        this.SubscribeAny<UserEvent.BypassMonetizationChanged>();
        this.SubscribeAny<UserEvent.Registered>();
        this.SubscribeAny<UserEvent.Deleted>();
        this.SubscribeAny<UserEvent.DisabledChanged>();
    }

    protected override async Task ProcessEvent(object evt, CancellationToken cancellationToken)
    {
        if (evt is SubscriptionEvent.SubscriberEvent se && !IsMonetization(se))
            return;
        using var scope = serviceScopeFactory.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (evt is SubscriptionEvent.NewSubscriber newSub && newSub.Subscriber.GetApplicationUserId() is null)
        {
            var policies = await settingsRepository.GetSettingAsync<PoliciesSettings>() ?? new PoliciesSettings();
            var email = newSub.Subscriber.Customer.Email.Get();
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                RequiresEmailConfirmation = policies.RequiresConfirmedEmail,
                RequiresApproval = policies.RequiresUserApproval,
                Created = DateTimeOffset.UtcNow,
                Approved = false
            };
            var created = await userManager.CreateAsync(user);
            if (created.Succeeded)
            {
                await AttachUserIdToSubscriber(user.Id, newSub);
                var callbackGenerator = scope.ServiceProvider.GetRequiredService<CallbackGenerator>();
                callbackGenerator.BaseUrl = newSub.RequestBaseUrl;
                EventAggregator.Publish(await UserEvent.Registered.Create(user, null, callbackGenerator));
            }
        }

        if (evt is SubscriptionEvent.SubscriberActivated or SubscriptionEvent.SubscriberDisabled ||
            (evt is SubscriptionEvent.PlanStarted ps && ps.PreviousPlan.Id != ps.Subscriber.Plan.Id))
        {
            var subscriber = ((SubscriptionEvent.SubscriberEvent)evt).Subscriber;
            if (subscriber.GetApplicationUserId() is { } subscriberUserId)
            {
                await using var ctx = dbContextFactory.CreateContext();
                await UpdateUserAccessRestrictions(ctx, subscriber.OfferingId, [subscriberUserId]);
            }
        }

        if (evt is SubscriptionEvent.PlanUpdated pu && monetizationSettingsAccessor.Settings.OfferingId == pu.Plan.OfferingId)
        {
            await using var ctx = dbContextFactory.CreateContext();
            await UpdateUserAccessRestrictions(ctx, pu.Plan);
        }


        if (evt is UserEvent.BypassMonetizationChanged changed && monetizationSettingsAccessor.Settings is
            {
                OfferingId: { } byPassOfferingId,
                DefaultPlanId: { } byPassDefaultPlanId
            })
        {
            await using var ctx = dbContextFactory.CreateContext();
            var userSub = await ctx.Subscribers.GetBySelector(byPassOfferingId, CustomerSelector.ByIdentity(SubscriberDataExtensions.IdentityType, changed.User.Id));
            if (userSub is not null)
            {
                await UpdateUserAccessRestrictions(ctx, byPassOfferingId, [changed.User.Id]);
            }
            else if (!changed.Bypass)
            {
                var inserted = await MigrateUsers(byPassOfferingId, byPassDefaultPlanId, OneUserQuery, parameters =>
                {
                    parameters.Add("userId", changed.User.Id);
                    parameters.Add("email", changed.User.Email);
                    parameters.Add("customerId", CustomerData.GenerateId());
                });
                if (inserted.Length == 1)
                {
                    var s = await ctx.Subscribers.GetByCustomerId(inserted[0].CustomerId, byPassOfferingId);
                    if (s is not null)
                        EventAggregator.Publish(new SubscriptionEvent.NewSubscriber(s, changed.RequestBaseUrl));
                }
            }
        }

        if (evt is UserEvent.DisabledChanged { Disabled: true, Source: not nameof(MonetizationHostedService) } disabledChanged &&
            monetizationSettingsAccessor.Settings is { OfferingId: { } dcOfferingId })
        {
            await using var ctx = dbContextFactory.CreateContext();
            var sub = await ctx.Subscribers.GetBySelector(dcOfferingId,
                CustomerSelector.ByIdentity(SubscriberDataExtensions.IdentityType, disabledChanged.User.Id));
            if (sub is { IsSuspended: false })
            {
                await subsService.Suspend(sub.Id, "Account disabled by administrator");
            }
        }

        if (evt is UserEvent.Registered reg && monetizationSettingsAccessor.Settings is
            {
                OfferingId: { } offeringId,
                DefaultPlanId: { } defaultPlanId
            })
        {
            if (reg.User.BypassMonetization)
                return;

            if (await userService.IsAdminUser(reg.User))
                return;
            await using var ctx = dbContextFactory.CreateContext();
            var userSub = await ctx.Subscribers.GetBySelector(offeringId, CustomerSelector.ByIdentity(SubscriberDataExtensions.IdentityType, reg.User.Id));
            if (userSub is not null)
                return;
            var inserted = (await MigrateUsers(offeringId, defaultPlanId, OneUserQuery, parameters =>
            {
                parameters.Add("userId", reg.User.Id);
                parameters.Add("email", reg.User.Email);
                parameters.Add("customerId", CustomerData.GenerateId());
            }));
            if (inserted.Length == 1)
            {
                var s = await ctx.Subscribers.GetByCustomerId(inserted[0].CustomerId, offeringId);
                if (s is not null)
                    EventAggregator.Publish(new SubscriptionEvent.NewSubscriber(s, reg.RequestBaseUrl));
            }
        }
        else if (evt is UserEvent.Deleted deleted)
        {
            await using var ctx = dbContextFactory.CreateContext();
            await ctx.Database.GetDbConnection()
                .ExecuteAsync("""
                              DELETE FROM subs_subscribers s
                                  USING customers_identities ci
                              WHERE ci.customer_id = s.customer_id
                                AND ci.type = @type
                                AND ci.value = @id;
                              DELETE FROM customers_identities ci
                              WHERE ci.type = @type AND ci.value = @id;
                              """, new { type = Monetization.SubscriberDataExtensions.IdentityType, id = deleted.User.Id });
        }
        else if (evt is ResetUserAccessRestrictionsRequest)
        {
            // The settings at the time it runs, so the last reset in the queue matches the last settings saved
            await ResetUserAccessRestrictions(monetizationSettingsAccessor.Settings.OfferingId);
        }
    }

    record ResetUserAccessRestrictionsRequest;

    /// <summary>
    /// Recomputes the monetization access restrictions of the subscribers of the current offering and removes all the others.
    /// Without an offering, all of them are removed, so users don't stay locked out once monetization is deactivated.
    /// </summary>
    public Task ResetUserAccessRestrictions()
        => RunEvent(new ResetUserAccessRestrictionsRequest());

    private async Task AttachUserIdToSubscriber(string id, SubscriptionEvent.NewSubscriber newSub)
    {
        await using var ctx = dbContextFactory.CreateContext();
        await ctx.Database.GetDbConnection()
            .ExecuteAsync("""
                          INSERT INTO customers_identities (customer_id, type, value) VALUES (@customerId, @identityType, @userId)
                          ON CONFLICT (customer_id, type) DO NOTHING;
                          """, new { customerId = newSub.Subscriber.CustomerId, userId = id, identityType = SubscriberDataExtensions.IdentityType });
    }

    private bool IsMonetization(SubscriptionEvent.SubscriberEvent se)
        => monetizationSettingsAccessor.Settings.OfferingId == se.Subscriber.OfferingId;


    private const string AllUsersQuery = """
                                             WITH subs AS (
                                                 SELECT s.id, ci.value user_id
                                                 FROM subs_subscribers s
                                                 JOIN customers_identities ci ON ci.customer_id = s.customer_id
                                                 WHERE s.offering_id = @offeringId AND ci.type = @applicationUserId
                                             ),
                                             non_admin_users AS (
                                                 SELECT DISTINCT u."Id" user_id, u."Email" email
                                                 FROM "AspNetUsers" u
                                                       LEFT JOIN "AspNetUserRoles" ur ON u."Id" = ur."UserId"
                                                       LEFT JOIN "AspNetRoles" r ON r."Name"=@adminRole AND ur."RoleId" = r."Id"
                                                 WHERE r."Id" IS NULL
                                                 AND u."BypassMonetization" = false
                                             ),
                                             users_to_migrate AS (
                                                 SELECT u.user_id, u.email, NULL as customer_id
                                                 FROM non_admin_users u
                                                 LEFT JOIN subs s ON u.user_id = s.user_id
                                                 WHERE s.user_id IS NULL
                                             )
                                             """;

    private const string OneUserQuery = """
                                        WITH users_to_migrate AS (
                                            SELECT @userId as user_id, @email as email, @customerId as customer_id
                                        )
                                        """;

    public async Task<(string CustomerId, string UserId)[]> MigrateUsers(string? offeringId, string? planId, string usersQuery = AllUsersQuery, Action<DynamicParameters>? addParameters = null)
    {
        if (offeringId is null || planId is null)
            return Array.Empty<(string CustomerId, string UserId)>();
        await using var ctx = dbContextFactory.CreateContext();
        if (await ctx.Offerings.GetOfferingData(offeringId) is not { } offering ||
            offering.Plans
                .Where(p => p.Status == PlanData.PlanStatus.Active)
                .FirstOrDefault(p => p.Id == planId) is not { } plan)
            return Array.Empty<(string CustomerId, string UserId)>();

        var hasTrial = plan.TrialDays > 0;
        var dummy = new SubscriberData();
        dummy.Plan = plan;
        if (hasTrial)
            dummy.StartNextPlan(DateTimeOffset.UtcNow, hasTrial);

        DynamicParameters parameters = new(new
        {
            offeringId,
            planId,
            storeId = offering.App.StoreDataId,
            salt = RandomUtils.GetUInt256().ToString(),
            planStarted = dummy.PlanStarted,
            trialEnd = dummy.TrialEnd,
            periodEnd = dummy.PeriodEnd,
            gracePeriodEnd = dummy.GracePeriodEnd,
            paidAmount = dummy.PaidAmount,
            phase = (hasTrial ? SubscriberData.PhaseTypes.Trial : SubscriberData.PhaseTypes.Expired).ToString(),
            active = hasTrial,
            applicationUserId = SubscriberDataExtensions.IdentityType,
            adminRole = Roles.ServerAdmin
        });
        addParameters?.Invoke(parameters);
        var userIds = (await ctx.Database.GetDbConnection()
            .QueryAsync<(string CustomerId, string UserId)>($"""
                                {usersQuery},
                                customers_already_created AS (
                                    SELECT c.id AS customer_id, um.email, um.user_id  FROM users_to_migrate um
                                    JOIN customers_identities ci ON ci.type = 'Email' AND ci.value = um.email
                                    JOIN customers c ON c.id = ci.customer_id AND c.store_id = @storeId
                                    -- A billing address can outlive the account's login email.
                                    WHERE NOT EXISTS (
                                        SELECT 1 FROM customers_identities owner
                                        WHERE owner.customer_id = c.id AND owner.type = @applicationUserId
                                          AND owner.value <> um.user_id
                                    )
                                ),
                                customers_to_create AS (
                                    SELECT COALESCE(um.customer_id, 'cust_' || translate(encode(decode(md5(um.email || @salt), 'hex'), 'base64'), '/=+-', '')) AS customer_id, um.email, um.user_id FROM users_to_migrate um
                                        LEFT JOIN customers_already_created cac ON um.user_id = cac.user_id
                                    WHERE cac.user_id IS NULL
                                ),
                                customers_all AS (
                                      SELECT * FROM customers_to_create UNION ALL SELECT * FROM customers_already_created
                                ),
                                inserted_customers AS (
                                    INSERT INTO customers (id, store_id)
                                        SELECT customer_id, @storeId
                                        FROM customers_to_create cc
                                    RETURNING id, store_id
                                ),
                                inserted_email_identities AS (
                                    INSERT INTO customers_identities (customer_id, type, value)
                                           SELECT customer_id, 'Email', email FROM customers_to_create
                                        RETURNING customer_id, type, value
                                ),
                                inserted_userId_identities AS (
                                    INSERT INTO customers_identities (customer_id, type, value)
                                           SELECT customer_id, @applicationUserId, user_id FROM customers_all
                                          ON CONFLICT DO NOTHING
                                        RETURNING customer_id, type, value
                                ),
                                inserted_subs AS (
                                    INSERT INTO subs_subscribers (
                                    customer_id,
                                    offering_id,
                                    plan_id,
                                    plan_started,
                                    trial_end,
                                    period_end,
                                    grace_period_end,
                                    paid_amount,
                                    phase,
                                    active,
                                    optimistic_activation)
                                    SELECT um.customer_id,
                                           @offeringId,
                                           @planId,
                                           @planStarted,
                                           @trialEnd,
                                           @periodEnd,
                                           @gracePeriodEnd,
                                           @paidAmount,
                                           @phase,
                                           @active,
                                           false
                                           FROM customers_all um
                                    ON CONFLICT (customer_id, offering_id) DO NOTHING
                                    RETURNING customer_id
                                )
                                SELECT i.customer_id, COALESCE(u.value, ci.value) user_id
                                FROM inserted_subs i
                                LEFT JOIN customers_identities ci ON ci.type = @applicationUserId AND ci.customer_id = i.customer_id
                                LEFT JOIN inserted_userId_identities u ON u.customer_id = i.customer_id;
                                """, parameters)).ToArray();
        if (userIds.Length != 0)
        {
            await SubscriptionHostedService.UpdatePlanStats(ctx, plan.Id);
            await UpdateUserAccessRestrictions(ctx, plan.OfferingId, userIds.Select(c => c.UserId).ToArray());
            // We expect the caller to call NewSubscriberEvent.
        }

        return userIds;
    }

    private async Task UpdateUserAccessRestrictions(ApplicationDbContext ctx, PlanData plan)
        => await UpdateUserAccessRestrictions(ctx, plan.OfferingId, await GetUserIdsInPlan(ctx, plan));

    private async Task UpdateUserAccessRestrictions(ApplicationDbContext ctx, string offeringId, string[] userIds)
    {
        var updated = await UpdateUserAccessRestrictionsCore(ctx, offeringId, userIds);
        InvalidateSecurityStamps(updated);
        if (updated.Length == 0)
            return;

        await ctx.Users.UpdateStoreNoActiveUserForUsers(updated.Select(update => update.UserId).ToArray());
        EventAggregator.Publish(new MonetizationAccessUpdated(updated));
    }

    private async Task ResetUserAccessRestrictions(string? offeringId)
    {
        await using var strategyContext = dbContextFactory.CreateContext();
        (string UserId, bool Restricted)[] committing = [];
        var updated = await strategyContext.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var ctx = dbContextFactory.CreateContext();
            await using var transaction = await ctx.Database.BeginTransactionAsync();
            string[] userIds = offeringId is null ? [] : await GetUserIdsInOffering(ctx, offeringId);
            (string UserId, bool Restricted)[] recomputed = offeringId is null ? [] : await UpdateUserAccessRestrictionsCore(ctx, offeringId, userIds);
            var removed = await ctx.Database.GetDbConnection()
                .QueryAsync<string>("""
                                    DELETE FROM user_access_restrictions
                                    WHERE type = @restrictionType AND user_id <> ALL(@userIds)
                                    RETURNING user_id
                                    """, new { restrictionType = UserAccessRestrictionConstants.Monetization, userIds });
            (string UserId, bool Restricted)[] changes = [.. recomputed, .. removed.Select(userId => (userId, false))];
            if (changes.Length != 0)
                await ctx.Users.UpdateStoreNoActiveUserForUsers(changes.Select(update => update.UserId).ToArray());
            // A retry after a lost commit response finds nothing left to change, so it reports the changes of the commit
            if (changes.Length == 0)
                return committing;
            committing = changes;
            await transaction.CommitAsync();
            return changes;
        });
        InvalidateSecurityStamps(updated);
        if (updated.Length != 0)
            EventAggregator.Publish(new MonetizationAccessUpdated(updated));
    }

    private void InvalidateSecurityStamps((string UserId, bool Restricted)[] updated)
    {
        foreach (var update in updated.Where(update => update.Restricted))
            securityStampInvalidator.Invalidate(update.UserId);
    }

    private static async Task<(string UserId, bool Restricted)[]> UpdateUserAccessRestrictionsCore(ApplicationDbContext ctx, string offeringId, string[] userIds)
    {
        if (userIds.Length == 0)
            return [];
        return (await ctx.Database.GetDbConnection()
            .QueryAsync<(string UserId, bool Restricted)>("""
                          WITH exempt_users AS (
                              SELECT "Id" AS user_id
                              FROM "AspNetUsers"
                              WHERE "BypassMonetization"
                              UNION
                              SELECT user_role."UserId"
                              FROM "AspNetUserRoles" user_role
                              JOIN "AspNetRoles" role ON role."Id" = user_role."RoleId"
                              WHERE role."Name" = @adminRole
                          ),
                          desired AS (
                              SELECT requested.user_id, exempt.user_id IS NULL AND NOT (ss.active AND EXISTS (
                                  SELECT 1 FROM subs_plans_features plan_feature
                                  JOIN subs_features feature ON feature.id = plan_feature.feature_id
                                  WHERE plan_feature.plan_id = ss.plan_id AND feature.custom_id = @canAccessFeature
                              )) AS restricted
                              FROM unnest(@userIds) AS requested(user_id)
                              JOIN customers_identities ci ON ci.type = @applicationUserId AND ci.value = requested.user_id
                              JOIN subs_subscribers ss ON ss.customer_id = ci.customer_id
                              LEFT JOIN exempt_users exempt ON exempt.user_id = requested.user_id
                              JOIN "AspNetUsers" ON "AspNetUsers"."Id" = requested.user_id
                              WHERE ss.offering_id = @offeringId
                          ),
                          deleted AS (
                              DELETE FROM user_access_restrictions restriction
                              USING desired
                              WHERE restriction.user_id = desired.user_id
                                AND restriction.type = @restrictionType
                                AND NOT desired.restricted
                              RETURNING restriction.user_id, false AS restricted
                          ),
                          inserted AS (
                              INSERT INTO user_access_restrictions (user_id, type, created_at)
                              SELECT user_id, @restrictionType, NOW()
                              FROM desired
                              WHERE restricted
                              ON CONFLICT DO NOTHING
                              RETURNING user_id, true AS restricted
                          ),
                          changed AS (
                              SELECT * FROM deleted
                              UNION ALL
                              SELECT * FROM inserted
                          ),
                          stamps AS (
                              UPDATE "AspNetUsers" users
                              SET "SecurityStamp" = translate(encode(decode(md5(users."Id" || @salt), 'hex'), 'base64'), '/=+-', ''),
                                  "ConcurrencyStamp" = md5(users."Id" || @salt || 'concurrency')
                              FROM changed
                              WHERE users."Id" = changed.user_id AND changed.restricted
                              RETURNING users."Id"
                          )
                          SELECT user_id, restricted
                          FROM changed
                          """,
                new
                {
                    userIds,
                    offeringId,
                    applicationUserId = SubscriberDataExtensions.IdentityType,
                    canAccessFeature = MonetizationFeatures.CanAccess,
                    adminRole = Roles.ServerAdmin,
                    restrictionType = UserAccessRestrictionConstants.Monetization,
                    salt = RandomUtils.GetUInt256().ToString()
                })).ToArray();
    }

    private static async Task<string[]> GetUserIdsInPlan(ApplicationDbContext ctx, PlanData plan)
        => (await ctx.Database.GetDbConnection()
                .QueryAsync<string>("""
                                    SELECT ci.value
                                    FROM subs_subscribers s
                                    JOIN customers_identities ci ON ci.customer_id = s.customer_id
                                    WHERE s.offering_id=@offeringId AND s.plan_id = @planId AND ci.type = @applicationUserId
                                    """, new { planId = plan.Id, offeringId = plan.OfferingId, applicationUserId = SubscriberDataExtensions.IdentityType }))
            .ToArray();

    private static async Task<string[]> GetUserIdsInOffering(ApplicationDbContext ctx, string offeringId)
        => (await ctx.Database.GetDbConnection()
                .QueryAsync<string>("""
                                    SELECT ci.value
                                    FROM subs_subscribers s
                                    JOIN customers_identities ci ON ci.customer_id = s.customer_id
                                    WHERE s.offering_id = @offeringId AND ci.type = @applicationUserId
                                    """, new { offeringId, applicationUserId = SubscriberDataExtensions.IdentityType }))
            .ToArray();
}
