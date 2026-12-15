#nullable enable
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Client.Models;
using BTCPayServer.Data;
using BTCPayServer.Filters;
using BTCPayServer.Models;
using BTCPayServer.Plugins.Monetization;
using BTCPayServer.Plugins.Translations;
using BTCPayServer.Services;
using BTCPayServer.Views.UIStoreMembership;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using NicolasDorier.RateLimits;
using BTCPayServer.Logging;
using Microsoft.Extensions.Logging;

namespace BTCPayServer.Plugins.Subscriptions.Controllers;


[AllowAnonymous]
[Storefront]
[Area(SubscriptionsPlugin.Area)]
[Route("plan-checkout/{planCheckoutId}")]
public class UIPlanCheckoutController(
    ApplicationDbContextFactory dbContextFactory,
    LinkGenerator linkGenerator,
    UriResolver uriResolver,
    IStringLocalizer stringLocalizer,
    TranslationsAccessor translationsAccessor,
    SubscriptionHostedService subsService,
    CallbackGenerator callbackGenerator,
    Logs logs)
    : UISubscriptionControllerBase(dbContextFactory, linkGenerator, stringLocalizer, subsService, logs)
{
    [HttpGet]
    public async Task<IActionResult> PlanCheckout(string planCheckoutId)
    {
        await using var ctx = DbContextFactory.CreateContext();
        var checkout = await ctx.PlanCheckouts.GetCheckout(planCheckoutId);
        var plan = checkout?.Plan;
        if (plan is null || checkout is null)
            return NotFound();
        string? prefilledEmail = null;
        if (checkout.Subscriber is not null)
            prefilledEmail = checkout.Subscriber.Customer.Email.Get();
        else if (checkout.NewSubscriberEmail is not null)
            prefilledEmail = checkout.NewSubscriberEmail;
        var vm = new PlanCheckoutViewModel()
        {
            CheckoutId = planCheckoutId,
            BaseUrl = callbackGenerator.GetRequestBaseUrl(),
            StoreBranding = await StoreBrandingViewModel.CreateAsync(Request, uriResolver, plan.Offering.App.StoreData.GetStoreBlob()),
            StoreName = plan.Offering.App.StoreData.StoreName,
            Title = plan.Name,
            Data = plan,
            Email = prefilledEmail,
            IsPrefilled = prefilledEmail?.IsValidEmail() is true,
            IsTrial = checkout.IsTrial
        };
        return View(vm);
    }

    [HttpGet("~/plan-checkout/default-redirect")]
    public async Task<IActionResult> PlanCheckoutDefaultRedirect(string? planCheckoutId = null)
    {
        if (planCheckoutId is null)
            return NotFound();
        await using var ctx = DbContextFactory.CreateContext();
        var checkout = await ctx.PlanCheckouts.GetCheckout(planCheckoutId);
        if (checkout is null)
            return NotFound();

        var storeBlob = checkout.Plan.Offering.App.StoreData.GetStoreBlob();
        await translationsAccessor.UseStoreLanguage(storeBlob.StorefrontLanguage);
        return View(new PlanCheckoutDefaultRedirectViewModel(checkout)
        {
            StoreBranding = await StoreBrandingViewModel.CreateAsync(Request, uriResolver, storeBlob),
            StoreName = checkout.Plan.Offering.App.StoreData.StoreName,
        });
    }

    [HttpPost]
    public async Task<IActionResult> PlanCheckout(string planCheckoutId, PlanCheckoutViewModel vm,
        [FromServices] MonetizationSettings monetizationSettings,
        [FromServices] IRateLimitService rateLimitService,
        CancellationToken cancellationToken = default)
    {
        await using var ctx = DbContextFactory.CreateContext();
        var checkout = await ctx.PlanCheckouts.GetCheckout(planCheckoutId);
        if (checkout is null)
            return NotFound();
        var checkoutInvoice = checkout.InvoiceId is null ? null : await ctx.Invoices.FindAsync([checkout.InvoiceId], cancellationToken);
        if (checkoutInvoice is not null)
        {
            var status = checkoutInvoice.GetInvoiceState().Status;

            if (status is InvoiceStatus.Settled && checkout.GetRedirectUrl() is string url)
                return Redirect(url);
            if (status is not (InvoiceStatus.Expired or InvoiceStatus.Invalid))
                return RedirectToInvoiceCheckout(checkoutInvoice.Id);
        }

        var subscriber = checkout.Subscriber;
        CustomerSelector? customerSelector = null;
        if (subscriber is null)
        {
            if (checkout.NewSubscriberEmail is null)
            {
                if (!vm.Email.IsValidEmail())
                    ModelState.AddModelError(nameof(vm.Email), "Invalid email format");
                if (!ModelState.IsValid)
                    return await PlanCheckout(planCheckoutId);

                if (checkout.NewSubscriber && checkout.Plan.OfferingId == monetizationSettings.OfferingId &&
                    !await rateLimitService.Throttle(ZoneLimits.Register, HttpContext.Connection.RemoteIpAddress, cancellationToken))
                    return new TooManyRequestsResult(ZoneLimits.Register);

                checkout.NewSubscriberEmail = vm.Email;
                await ctx.SaveChangesAsync();
            }

            customerSelector = CustomerSelector.ByEmail(checkout.NewSubscriberEmail);
            if (checkout.NewSubscriber)
            {
                var sub = await ctx.Subscribers.GetBySelector(checkout.Plan.OfferingId, customerSelector);
                if (sub is not null)
                {
                    ModelState.AddModelError(nameof(vm.Email), "This email already has a subscription to this offering");
                    return await PlanCheckout(planCheckoutId);
                }
            }
        }
        else
        {
            ModelState.Remove(nameof(vm.Email));
        }
        return await RedirectToPlanCheckoutPayment(planCheckoutId, cancellationToken);
    }
}
