#nullable enable
using System.Linq;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Models;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using BTCPayServer.Data;
using BTCPayServer.Data.Subscriptions;
using BTCPayServer.Events;
using BTCPayServer.Plugins.Monetization;
using BTCPayServer.Plugins.Subscriptions;
using BTCPayServer.Services;
using BTCPayServer.Services.Stores;
using BTCPayServer.Views.Server;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using Xunit;
using static BTCPayServer.Tests.SubscriptionTests;
using static Microsoft.Playwright.Assertions;

namespace BTCPayServer.Tests;

public class MonetizationTests(ITestOutputHelper helper) : UnitTestBase(helper)
{
    [Fact]
    [Trait("Playwright", "Playwright-2")]
    public async Task EnrollsUsersSeparatelyWhenABillingEmailIsReused()
    {
        await using var s = CreatePlaywrightTester(newDb: true);
        await s.StartAsync();
        await s.RegisterNewUser(true);
        await s.CreateNewStore();
        await GoToMonetization(s);
        await s.ClickPagePrimary();
        await s.ConfirmModal();
        await s.FindAlertMessage(partialText: "Monetization activated");

        var first = await s.Server.WaitForEvent<SubscriptionEvent.NewSubscriber>(
            () => CreateUser(s, "first@example.com"));
        var factory = s.Server.PayTester.GetService<ApplicationDbContextFactory>();
        const string email = "billing@example.com";
        await using (var ctx = factory.CreateContext())
        {
            var customer = await ctx.Customers.Include(c => c.CustomerIdentities)
                .SingleAsync(c => c.Id == first.Subscriber.CustomerId);
            customer.Email.Set(email);
            await ctx.SaveChangesAsync();
        }

        var second = await s.Server.WaitForEvent<SubscriptionEvent.NewSubscriber>(
            () => CreateUser(s, email), evt => evt.Subscriber.Customer.Email.Get() == email);
        Assert.NotEqual(first.Subscriber.CustomerId, second.Subscriber.CustomerId);
        Assert.NotNull(second.Subscriber.GetApplicationUserId());
        Assert.NotEqual(first.Subscriber.GetApplicationUserId(), second.Subscriber.GetApplicationUserId());
    }

    [Fact]
    [Trait("Playwright", "Playwright-2")]
    public async Task DoesNotAttachNewSubscriberToExistingUser()
    {
        await using var s = CreatePlaywrightTester(newDb: true);
        await s.StartAsync();
        await s.RegisterNewUser(true);
        await CreateUser(s, "existing-user@gmail.com");

        await s.CreateNewStore();
        await GoToMonetization(s);
        await s.ClickPagePrimary();
        await s.ConfirmModal();
        await s.FindAlertMessage(partialText: "Monetization activated");

        SubscriptionEvent.NewSubscriber newSubscriber;
        await using (await s.SwitchPage())
        {
            newSubscriber = await s.Server.WaitForEvent<SubscriptionEvent.NewSubscriber>(async () =>
            {
                await s.GoToUrl("/monetization/new-user");
                await s.Page.FillAsync(".plan-checkout__email", "existing-user@gmail.com");
                await s.ClickPagePrimary();
            });
            await s.Server.WaitForEvent<UserEvent.Registered>(async () =>
            {
                await s.GoToUrl("/monetization/new-user");
                await s.Page.FillAsync(".plan-checkout__email", "new-user@gmail.com");
                await s.ClickPagePrimary();
            }, evt => evt.User.Email == "new-user@gmail.com");
        }

        var dbContextFactory = s.Server.PayTester.GetService<ApplicationDbContextFactory>();
        await using var ctx = dbContextFactory.CreateContext();
        var subscriber = await ctx.Subscribers.GetBySelector(
            newSubscriber.Subscriber.OfferingId,
            CustomerSelector.ByEmail("existing-user@gmail.com"));
        Assert.NotNull(subscriber);
        Assert.Null(subscriber.GetApplicationUserId());
    }

    [Fact]
    [Trait("Playwright", "Playwright-2")]
    public async Task DoesNotLockOutAdminSubscriber()
    {
        await using var s = CreatePlaywrightTester(newDb: true);
        await s.StartAsync();
        await s.RegisterNewUser(true);
        await s.CreateNewStore();
        await GoToMonetization(s);
        await s.ClickPagePrimary();
        await s.ConfirmModal();
        await s.FindAlertMessage(partialText: "Monetization activated");

        var newSubscriber = await s.Server.WaitForEvent<SubscriptionEvent.NewSubscriber>(async () =>
        {
            await CreateUser(s, "subscriber-admin@gmail.com");
        });
        var userId = newSubscriber.Subscriber.GetApplicationUserId();
        Assert.NotNull(userId);
        var userService = s.Server.PayTester.GetService<UserService>();
        Assert.True(await userService.SetAdminUser(userId, true));
        Assert.IsType<UserService.SetDisabledResult.Success>(
            await userService.SetAccessRestriction(userId, UserAccessRestrictionConstants.Monetization, true));

        var eventAggregator = s.Server.PayTester.GetService<EventAggregator>();
        eventAggregator.Publish(new SubscriptionEvent.SubscriberDisabled(
            newSubscriber.Subscriber,
            SubscriptionEvent.DisabledReason.Expired));
        // This registration is processed later on the same FIFO queue, so its subscriber event is a completion marker.
        await s.Server.WaitForEvent<SubscriptionEvent.NewSubscriber>(async () =>
        {
            await CreateUser(s, "queue-marker@gmail.com");
        }, evt => evt.Subscriber.Customer.Email.Get() == "queue-marker@gmail.com");

        var dbContextFactory = s.Server.PayTester.GetService<ApplicationDbContextFactory>();
        ApplicationUser admin;
        await using (var ctx = dbContextFactory.CreateContext())
        {
            admin = (await ctx.Users.FindAsync(userId))!;
            Assert.NotNull(admin);
            Assert.Null(await ctx.UserAccessRestrictions.FindAsync(userId, UserAccessRestrictionConstants.Monetization));
            admin.EmailConfirmed = true;
            admin.Approved = true;
            var subscriber = await ctx.Subscribers.FindAsync(newSubscriber.Subscriber.Id);
            Assert.NotNull(subscriber);
            subscriber.IsActive = false;
            await ctx.SaveChangesAsync();
        }

        Assert.IsType<UserService.SetDisabledResult.Success>(
            await userService.SetAccessRestriction(userId, UserAccessRestrictionConstants.Monetization, true));
        await s.Server.WaitForEvent<MonetizationHostedService.MonetizationAccessUpdated>(() =>
        {
            eventAggregator.Publish(new UserEvent.BypassMonetizationChanged(admin, false, newSubscriber.RequestBaseUrl));
            return Task.CompletedTask;
        }, update => update.Updated.Contains((userId, false)));

        await using (var ctx = dbContextFactory.CreateContext())
        {
            admin = (await ctx.Users.FindAsync(userId))!;
            Assert.Null(await ctx.UserAccessRestrictions.FindAsync(userId, UserAccessRestrictionConstants.Monetization));
        }
        Assert.True(await userService.CanLogin(new UserService.CanLoginContext(admin)));
    }

    [Fact]
    [Trait("Playwright", "Playwright-2")]
    public async Task CanMonetizeServer()
    {
        await using var s = CreatePlaywrightTester(newDb: true);
        await s.StartAsync();
        await s.RegisterNewUser(true);
        await CreateUser(s, "old-guest@gmail.com");

        await s.CreateNewStore();
        await GoToMonetization(s);
        await s.ClickPagePrimary();
        await s.ConfirmModal();

        await s.FindAlertMessage(partialText: "Monetization activated");

        await s.GoToUrl("/account/billing");
        await s.FindAlertMessage(StatusMessageModel.StatusSeverity.Error, partialText: "No billing subscription is associated with your account.");
        await GoToMonetization(s);

        // Creating a new user, should create a new subscriber
        var ev = await s.Server.WaitForEvent<SubscriptionEvent.NewSubscriber>(async () =>
        {
            await CreateUser(s, "new-guest@gmail.com");
        });
        Assert.Equal("new-guest@gmail.com", ev.Subscriber.Customer.Email.Get());

        // Old guest should still be able to log... they didn't migrated.
        await CanLog(s, "old-guest@gmail.com");
        await CanLog(s, "new-guest@gmail.com", "You must have a confirmed email to log in.");
        await AssertSubscribed(s, "new-guest@gmail.com", true);
        await AssertSubscribed(s, "old-guest@gmail.com", false);

        // When migrating users, only old-guest should be migrated.
        // Not the admin, and not the new guest, who is already migrated.
        await ClickSetupOffering(s);
        await s.Page.ClickAsync("#migrate-users-button");
        await s.ConfirmModal();
        await s.FindAlertMessage(partialText: "1 users migrated to the plan");
        await AssertSubscribed(s, "old-guest@gmail.com", true);
        await AssertSubscribed(s, "new-guest@gmail.com", true);

        // Now, let's try to demonetize the server and remigrate users
        await Demonetize(s);
        await s.ClickPagePrimary();
        await s.Page.SetCheckedAsync("#ActivateModal_MigrateExistingUsers", true);
        await s.ConfirmModal();
        await s.FindAlertMessage(partialText: "(2 migrated users)");
        await AssertSubscribed(s, "old-guest@gmail.com", true);
        await AssertSubscribed(s, "new-guest@gmail.com", true);

        // Now, let's try to demonetize the server and remigrate users, on a new store!
        await Demonetize(s);
        await CreateUser(s, "old2-guest@gmail.com");
        var (_, storeId) = await s.CreateNewStore();
        await GoToMonetization(s);
        await s.ClickPagePrimary();
        await s.Page.SelectOptionAsync("#ActivateModal_SelectedStoreId", storeId);
        await s.Page.SetCheckedAsync("#ActivateModal_MigrateExistingUsers", true);
        await s.ConfirmModal();
        // Normally, old2-guest, new-guest and old-guest should be migrated.
        await s.FindAlertMessage(partialText: "(3 migrated users)");
        await AssertSubscribed(s, "old2-guest@gmail.com", true);
        await AssertSubscribed(s, "old-guest@gmail.com", true);
        await AssertSubscribed(s, "new-guest@gmail.com", true);

        // Setup the server's email
        await s.Page.ClickAsync("text=Configure server email settings");
        await s.Page.ClickAsync("#server-email-collapse a");
        await new PMO.ConfigureEmailPMO(s).FillMailPit();
        await GoToMonetization(s);
        // Normally, the store's email should be set up, as the server email is set as fallback.
        await Expect(s.Page.Locator(".icon-checkmark")).ToHaveCountAsync(3);
        var offeringPMO = await GoToOffering(s);
        await offeringPMO.AssertActiveSubscribers(3);

        await using (await s.SwitchPage())
        {
            await s.GoToUrl("/");
            await s.Page.ClickAsync("#Register");
            await s.Page.FillAsync("#emailInput", "normal-guest@gmail.com");

            var newEmail = await s.Server.AssertHasEmail(async () =>
            {
                await s.ClickPagePrimary();
            });
            Assert.Equal("Confirm your email address", newEmail.Subject);
            await s.ClickOnEmailLink(newEmail);
            await s.FindAlertMessage(StatusMessageModel.StatusSeverity.Info, partialText: "Your email has been confirmed. Please set your password.");
            await s.Page.FillAsync("#Password", s.Password);
            await s.Page.FillAsync("#ConfirmPassword", s.Password);
            await s.ClickPagePrimary();
        }
        await s.FastReloadAsync();
        await offeringPMO.AssertActiveSubscribers(4);

        // What happen if normal-guest reaches end of the trial period?
        await offeringPMO.GoToSubscribers();
        await offeringPMO.ToggleTestSubscriber("normal-guest@gmail.com");
        await s.FindAlertMessage(partialText: "Subscriber normal-guest@gmail.com is now test");

        var offeringUrl = s.Page.Url;
        await s.GoToStore();
        await s.AddDerivationScheme();
        await s.GoToUrl(offeringUrl);

        await using (var portal = await offeringPMO.GoToPortal("normal-guest@gmail.com"))
        {
            await portal.GoToNextPhase();
            await using (await s.SwitchPage())
            {
                // Login should redirect to the portal
                await s.GoToUrl("/");
                await s.LogIn("normal-guest@gmail.com");
                await portal.AssertCallToAction(SubscriptionTests.PortalPMO.CallToAction.Danger);
                await portal.ClickCallToAction();

                await s.Server.WaitForEvent<SubscriptionEvent.SubscriberActivated>(async () =>
                {
                    await s.PayInvoice(mine: true, clickRedirect: false);
                });
                await s.Page.ClickAsync("#StoreLink");
                await s.FindAlertMessage();

                await s.FastReloadAsync();
                await s.Page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
                await portal.AssertNoCallToAction();

                await s.GoToUrl("/");
                await s.LogIn("normal-guest@gmail.com");
                await s.CreateNewStore();
            }
        }

        // Now, the admin decides to remove can-access form plan. This should cut off access
        await offeringPMO.GoToPlans();
        var edit = await offeringPMO.Edit("Starter Plan");
        edit.DisableFeatures = ["can-access"];

        var accessUpdated = await s.Server.WaitForEvent<MonetizationHostedService.MonetizationAccessUpdated>(async () =>
        {
            await edit.Save();
        });
        Assert.Equal(4, accessUpdated.Updated.Length);
        Assert.All(accessUpdated.Updated, (o) => Assert.True(o.Restricted));

        // Subscribers aren't suspended... they have a valid subscription, just not one allowing access.
        await s.FastReloadAsync();
        await offeringPMO.AssertActiveSubscribers(4);
        await using (await s.SwitchPage())
        {
            // Should not be able to login anymore
            await s.GoToUrl("/");
            await s.LogIn("normal-guest@gmail.com");
            await s.FindAlertMessage(StatusMessageModel.StatusSeverity.Warning, partialText: "Your plan does not allow you to log in.");
        }

        // Now, the admin creates a new plan and allows users to upgrade.
        var add = await offeringPMO.AddPlan();
        add.PlanName = "Pro Plan";
        add.Price = "100";
        add.EnableFeatures = ["can-access"];
        await add.Save();
        edit = await offeringPMO.Edit("Starter Plan");
        edit.PlanChanges = [SubscriptionTests.AddEditPlanPMO.PlanChangeType.Upgrade];
        await edit.Save();

        // The user should be proposed to upgrade
        await using (await s.SwitchPage())
        {
            await s.GoToUrl("/");
            await s.LogIn("normal-guest@gmail.com");
            await s.ClickPagePrimary();
            await s.Server.WaitForEvent<SubscriptionEvent.PlanStarted>(async () =>
            {
                await s.PayInvoice(mine: true, clickRedirect: true);
            });

            // And after payment, he should be able to log in again
            await s.GoToUrl("/");
            await s.LogIn("normal-guest@gmail.com");
            await s.GoToProfile("ManageBilling");
            var portal = new SubscriptionTests.PortalPMO(s, null);
            await portal.AssertPlan("Pro Plan");
            await portal.AssertNoCallToAction();
        }

        await offeringPMO.GoToSubscribers();
        await s.Server.WaitForEvent<MonetizationHostedService.MonetizationAccessUpdated>(async () =>
        {
            await offeringPMO.Suspend("normal-guest@gmail.com", "You are banned!");
        });

        // The user should be banned, unable to connect to the portal.
        await using (await s.SwitchPage())
        {
            await s.GoToUrl("/");
            await s.LogIn("normal-guest@gmail.com");
            var portal = new SubscriptionTests.PortalPMO(s, null);
            await portal.AssertCallToAction(SubscriptionTests.PortalPMO.CallToAction.Danger, noticeTitle: "Access suspended");
        }

        // Now, the admin deletes a user; this should delete the subscriber too
        await s.GoToServer(ServerNavPages.Users);
        var users = new PMO.UsersPMO(s);
        await users.DeleteUser("normal-guest@gmail.com");

        await GoToMonetization(s);
        await GoToOffering(s);
        await offeringPMO.GoToSubscribers();
        await offeringPMO.AssertHasNotSubscriber("normal-guest@gmail.com");
    }

    [Fact]
    [Trait("Playwright", "Playwright-2")]
    public async Task CanBypassMonetizationForUsers()
    {
        await using var s = CreatePlaywrightTester(newDb: true);
        await s.StartAsync();
        await s.RegisterNewUser(true);
        await s.CreateNewStore();
        await GoToMonetization(s);
        await s.ClickPagePrimary();
        await s.ConfirmModal();
        await s.FindAlertMessage(partialText: "Monetization activated");

        // Case 1: Create user with bypass — should not be enrolled and can log in freely
        await CreateUserAsAdmin(s, "skip-monetization@gmail.com", byPassMonetization: true);
        await AssertSubscribed(s, "skip-monetization@gmail.com", false);
        await CanLog(s, "skip-monetization@gmail.com");

        // Case 2: Create user without bypass — should be enrolled
        var ev = await s.Server.WaitForEvent<SubscriptionEvent.NewSubscriber>(async () =>
        {
            await CreateUserAsAdmin(s, "enrolled-invited@gmail.com", byPassMonetization: false);
        });
        Assert.Equal("enrolled-invited@gmail.com", ev.Subscriber.Customer.Email.Get());
        await AssertSubscribed(s, "enrolled-invited@gmail.com", true);
        await CanLog(s, "enrolled-invited@gmail.com");

        // Case 3: Edit user — add bypass to already enrolled user
        await SetBypassMonetization(s, "enrolled-invited@gmail.com", true);
        await CanLog(s, "enrolled-invited@gmail.com");

        // Plan updates should clear stale monetization restrictions for bypass users.
        var userId = ev.Subscriber.GetApplicationUserId();
        Assert.NotNull(userId);
        var userService = s.Server.PayTester.GetService<UserService>();
        Assert.IsType<UserService.SetDisabledResult.Success>(
            await userService.SetAccessRestriction(userId, UserAccessRestrictionConstants.Monetization, true));
        await s.Server.WaitForEvent<MonetizationHostedService.MonetizationAccessUpdated>(() =>
        {
            s.Server.PayTester.GetService<EventAggregator>().Publish(new SubscriptionEvent.PlanUpdated(ev.Subscriber.Plan));
            return Task.CompletedTask;
        }, update => update.Updated.Contains((userId, false)));
        var dbContextFactory = s.Server.PayTester.GetService<ApplicationDbContextFactory>();
        await using (var ctx = dbContextFactory.CreateContext())
        {
            Assert.Null(await ctx.UserAccessRestrictions.FindAsync(userId, UserAccessRestrictionConstants.Monetization));
        }

        // Case 4: Edit user — remove bypass from user with no subscriber
        var ev2 = await s.Server.WaitForEvent<SubscriptionEvent.NewSubscriber>(async () =>
        {
            await SetBypassMonetization(s, "skip-monetization@gmail.com", false);
        });
        Assert.Equal("skip-monetization@gmail.com", ev2.Subscriber.Customer.Email.Get());
        await AssertSubscribed(s, "skip-monetization@gmail.com", true);

        // Case 5: Edit user — remove bypass from user who has a subscriber record
        await GoToMonetization(s);
        var offeringPMO = await GoToOffering(s);
        await offeringPMO.GoToSubscribers();
        await offeringPMO.ToggleTestSubscriber("enrolled-invited@gmail.com");
        await s.FindAlertMessage(partialText: "is now test");
        await using (var portal = await offeringPMO.GoToPortal("enrolled-invited@gmail.com", closeAfter: false))
        {
            await s.Server.WaitForEvent<SubscriptionEvent.SubscriberPhaseChanged>(portal.GoToNextPhase);
        }
        await s.Server.WaitForEvent<MonetizationHostedService.MonetizationAccessUpdated>(async () =>
        {
            await SetBypassMonetization(s, "enrolled-invited@gmail.com", false);
        });
        await using (await s.SwitchPage())
        {
            await s.GoToUrl("/");
            await s.LogIn("enrolled-invited@gmail.com");
            Assert.Contains("subscriber-portal", s.Page.Url);
        }
    }

    [Fact]
    [Trait("Playwright", "Playwright-2")]
    public async Task CanDemonetizeAndReuseOffering()
    {
        await using var s = CreatePlaywrightTester(newDb: true);
        await s.StartAsync();
        await s.RegisterNewUser(true);
        var lapsed = s.Server.NewAccount();
        lapsed.Password = s.Password;
        await lapsed.GrantAccessAsync();
        await lapsed.RegisterDerivationSchemeAsync("BTC");
        var lapsedClient = await lapsed.CreateClient(Policies.CanCreateInvoice);
        var disabled = s.Server.NewAccount();
        await disabled.RegisterAsync();

        await s.CreateNewStore();
        await GoToMonetization(s);
        await s.ClickPagePrimary();
        await s.Page.SetCheckedAsync("#ActivateModal_MigrateExistingUsers", true);
        await s.ConfirmModal();
        await s.FindAlertMessage(partialText: "(2 migrated users)");

        var settings = await s.Server.PayTester.GetService<SettingsRepository>().GetSettingAsync<MonetizationSettings>();
        var dbContextFactory = s.Server.PayTester.GetService<ApplicationDbContextFactory>();
        long subscriberId;
        await using (var ctx = dbContextFactory.CreateContext())
        {
            var subscriber = await ctx.Subscribers.GetBySelector(settings!.OfferingId,
                CustomerSelector.ByIdentity(SubscriberDataExtensions.IdentityType, lapsed.UserId));
            Assert.NotNull(subscriber);
            subscriberId = subscriber.Id;
        }

        // The trial ends without payment, so monetization restricts the user and blocks their store.
        var subsService = s.Server.PayTester.GetService<SubscriptionHostedService>();
        await s.Server.WaitForEvent<MonetizationHostedService.MonetizationAccessUpdated>(
            () => subsService.MoveTime(subscriberId, SubscriberData.PhaseTypes.Normal),
            update => update.Updated.Contains((lapsed.UserId, true)));
        var storeRepository = s.Server.PayTester.GetService<StoreRepository>();
        Assert.True((await storeRepository.FindStore(lapsed.StoreId))!.GetStoreBlob().NoActiveUser);

        // Disabling a user suspends their subscription, so they have both restrictions.
        var userService = s.Server.PayTester.GetService<UserService>();
        await s.Server.WaitForEvent<MonetizationHostedService.MonetizationAccessUpdated>(
            async () => Assert.IsType<UserService.SetDisabledResult.Success>(await userService.SetDisabled(disabled.UserId, true)),
            update => update.Updated.Contains((disabled.UserId, true)));

        await GoToMonetization(s);
        await Demonetize(s);

        await CanLog(s, lapsed.RegisterDetails.Email);
        await lapsedClient.CreateInvoice(lapsed.StoreId, new CreateInvoiceRequest { Amount = 0.001m, Currency = "BTC" });

        Assert.False(await userService.IsRestricted(disabled.UserId, UserAccessRestrictionConstants.Monetization));
        Assert.True(await userService.IsRestricted(disabled.UserId, UserAccessRestrictionConstants.Administrative));

        // Selecting the same offering again restores the restrictions of its subscribers.
        await s.Page.ClickAsync("text=Select existing offering");
        await s.Page.SelectOptionAsync("[name='SelectExistingOfferingModal.SelectedStoreId']", s.StoreId);
        await s.Page.SelectOptionAsync("[name='SelectExistingOfferingModal.SelectedOfferingId']", settings.OfferingId);
        await s.Page.SelectOptionAsync("[name='SelectExistingOfferingModal.SelectedPlanId']", settings.DefaultPlanId);
        await s.ConfirmModal();
        await s.FindAlertMessage(partialText: "Monetization order updated");

        Assert.True(await userService.IsRestricted(lapsed.UserId, UserAccessRestrictionConstants.Monetization));
        Assert.True((await storeRepository.FindStore(lapsed.StoreId))!.GetStoreBlob().NoActiveUser);
        Assert.True(await userService.IsRestricted(disabled.UserId, UserAccessRestrictionConstants.Monetization));
        Assert.True(await userService.IsRestricted(disabled.UserId, UserAccessRestrictionConstants.Administrative));
    }

    private async Task SetBypassMonetization(PlaywrightTester s, string email, bool bypass)
    {
        await s.GoToServer(ServerNavPages.Users);
        var users = new PMO.UsersPMO(s);
        await users.EditUser(email);
        var bypassCheckbox = s.Page.Locator("#BypassMonetization");
        await bypassCheckbox.SetCheckedAsync(bypass);
        await s.ClickPagePrimary();
        await s.FindAlertMessage(partialText: "User successfully updated");
    }


    private async Task<SubscriptionTests.OfferingPMO> GoToOffering(PlaywrightTester s)
    {
        await s.Page.ClickAsync("#go-to-offering");
        return new SubscriptionTests.OfferingPMO(s);
    }

    private async Task AssertSubscribed(PlaywrightTester s, string email, bool isSubscribed)
    {
        var settings = s.Server.PayTester.GetService<SettingsRepository>();
        var monetization = (await settings.GetSettingAsync<MonetizationSettings>() ?? new());
        var facto = s.Server.PayTester.GetService<ApplicationDbContextFactory>();
        await using var ctx = facto.CreateContext();
        var subscriber = await ctx.Subscribers.GetBySelector(monetization.OfferingId, CustomerSelector.ByEmail(email));
        if (isSubscribed)
            Assert.NotNull(subscriber);
        else
            Assert.Null(subscriber);
    }

    private static async Task Demonetize(PlaywrightTester s)
    {
        await ClickSetupOffering(s);
        await s.Page.ClickAsync("#demonetize-button");
        await s.ConfirmModal();
        await s.FindAlertMessage(partialText: "Monetization deactivated");
    }

    private static async Task ClickSetupOffering(PlaywrightTester s)
    {
        await s.Page.ClickAsync("text=Set up the offering");
    }

    private async Task CanLog(PlaywrightTester s, string email, string? error = null)
    {
        var newPage = await s.Browser.NewPageAsync();
        await using var c = await s.SwitchPage(newPage);
        await s.GoToUrl("/");
        await s.LogIn(email, s.Password);
        if (error is not null)
        {
            Assert.Contains("/login", s.Page.Url);
            await s.FindAlertMessage(StatusMessageModel.StatusSeverity.Warning, partialText: error);
        }
        else
            Assert.DoesNotContain("/login", s.Page.Url);
    }

    private async Task CreateUser(PlaywrightTester tester, string email)
    {
        var client = await tester.AsTestAccount().CreateClient();
        await client.CreateUser(new()
        {
            Email = email,
            Password = tester.Password
        });
    }
    private async Task CreateUserAsAdmin(PlaywrightTester s, string email, bool byPassMonetization = true)
    {
        await s.GoToUrl("/server/users/new");
        await s.Page.FillAsync("#Email", email);
        await s.Page.FillAsync("#Password", s.Password);
        await s.Page.FillAsync("#ConfirmPassword", s.Password);
        var emailConfirmed = s.Page.Locator("#EmailConfirmed");
        if (await emailConfirmed.IsVisibleAsync())
            await emailConfirmed.CheckAsync();
        var byPassMonetizationCheckbox = s.Page.Locator("#BypassMonetization");
        if (await byPassMonetizationCheckbox.IsVisibleAsync())
            await byPassMonetizationCheckbox.SetCheckedAsync(byPassMonetization);
        await s.ClickPagePrimary();
    }

    private static async Task GoToMonetization(PlaywrightTester s)
    {
        await s.GoToServer("MonetizationPlugin");
    }
}
