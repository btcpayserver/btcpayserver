using System.Linq;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Constants;
using BTCPayServer.Abstractions.Extensions;
using BTCPayServer.Client;
using BTCPayServer.Controllers;
using BTCPayServer.Data;
using BTCPayServer.Filters;
using BTCPayServer.Data.Subscriptions;
using BTCPayServer.Plugins.Subscriptions;
using BTCPayServer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using NicolasDorier.RateLimits;

namespace BTCPayServer.Plugins.Monetization.Controllers;

[Authorize(AuthenticationSchemes = AuthenticationSchemes.Cookie, Policy = Policies.CanViewProfile)]
[DisableableUI]
[Area(MonetizationPlugin.Area)]
public class UIUserMonetizationController(
    ApplicationDbContext ctx,
    MonetizationSettings settings,
    PoliciesSettings policies,
    LinkGenerator linkGenerator,
    CallbackGenerator callbackGenerator,
    IStringLocalizer stringLocalizer
    ) : Controller
{
    public IStringLocalizer StringLocalizer { get; } = stringLocalizer;

    [HttpGet("~/monetization/new-user")]
    [AllowAnonymous]
    [RateLimitsFilter(ZoneLimits.PublicInvoices, Scope = RateLimitsScope.RemoteAddress)]
    public async Task<IActionResult> NewUser()
    {
        if (settings is not { OfferingId: { } offeringId, DefaultPlanId: { } defaultPlanId })
            return NotFound();
        if (!policies.EnableRegistration)
            return NotFound();
        var plan = await ctx.Plans.GetPlanFromId(defaultPlanId, offeringId);
        if (plan is null)
            return NotFound();
        var checkout = new PlanCheckoutData()
        {
            PlanId = plan.Id,
            Plan = plan,
            NewSubscriber = true,
            IsTrial = plan.TrialDays > 0,
            BaseUrl = callbackGenerator.GetRequestBaseUrl()
        };
        ctx.PlanCheckouts.Add(checkout);
        await ctx.SaveChangesAsync();
        return Redirect(linkGenerator.PlanCheckout(checkout.Id, Request.GetRequestBaseUrl()));
    }

    [HttpGet("~/account/billing")]
    [Authorize(AuthenticationSchemes = $"{AuthenticationSchemes.LimitedLogin},{AuthenticationSchemes.Cookie}")]
    public async Task<IActionResult> ManageBilling(bool fastRedirect = false)
    {
        if (settings.OfferingId is not { } offeringId)
            return NotFound();
        var userId = User.GetId();
        var sub = await ctx.Subscribers.GetBySelector(offeringId, CustomerSelector.ByIdentity(SubscriberDataExtensions.IdentityType, userId));
        if (sub is null)
        {
            TempData[WellKnownTempData.ErrorMessage] = StringLocalizer["No billing subscription is associated with your account."].Value;
            return RedirectToAction(nameof(UIManageController.Index), "UIManage", new { area = "" });
        }

        // With fast redirect, if we detect there is no can-access and we have only one plan change,
        // we go straight to a hard migration. (Which reimburses the user for the unused part of his current plan)
        if (fastRedirect)
        {
            if (sub is { PlanId: { } planId } &&
                !await ctx.Plans.HasFeature(planId, MonetizationFeatures.CanAccess))
            {
                var planChanges =
                    await ctx.PlanChanges
                        .Include(o => o.PlanChange)
                        .Where(pc => pc.PlanId == planId)
                        .ToArrayAsync();
                if (planChanges.Length == 1)
                {
                    var upgradePlan = planChanges[0].PlanChange;
                    var checkout = new PlanCheckoutData(sub, upgradePlan)
                    {
                        BaseUrl = Request.GetRequestBaseUrl(),
                        IsTrial = upgradePlan.TrialDays > 0,
                        OnPay = PlanCheckoutData.OnPayBehavior.HardMigration
                    };
                    ctx.PlanCheckouts.Add(checkout);
                    await ctx.SaveChangesAsync();
                    return Redirect(linkGenerator.PlanCheckout(checkout.Id, Request.GetRequestBaseUrl()));
                }
            }
        }
        return await CreatePortalSession(sub);
    }

    private async Task<IActionResult> CreatePortalSession(SubscriberData sub)
    {
        var portal = new PortalSessionData()
        {
            BaseUrl = Request.GetRequestBaseUrl(),
            Subscriber = sub
        };
        ctx.PortalSessions.Add(portal);
        await ctx.SaveChangesAsync();
        return Redirect(linkGenerator.SubscriberPortalLink(portal.Id, portal.BaseUrl));
    }
}
