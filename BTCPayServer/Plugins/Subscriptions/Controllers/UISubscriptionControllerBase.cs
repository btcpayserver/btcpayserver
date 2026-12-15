using System;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Extensions;
using BTCPayServer.Abstractions.Models;
using BTCPayServer.Data;
using BTCPayServer.Logging;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace BTCPayServer.Plugins.Subscriptions.Controllers;

public class UISubscriptionControllerBase(
    ApplicationDbContextFactory dbContextFactory,
    LinkGenerator linkGenerator,
    IStringLocalizer stringLocalizer,
    SubscriptionHostedService subsService,
    Logs logs) : Controller
{
    public ApplicationDbContextFactory DbContextFactory { get; } = dbContextFactory;
    public SubscriptionHostedService SubsService { get; } = subsService;
    protected IStringLocalizer StringLocalizer => stringLocalizer;
    protected LinkGenerator LinkGenerator => linkGenerator;
    protected Logs Logs => logs;
    [NonAction]
    public RedirectResult RedirectToInvoiceCheckout(string invoiceId) => Redirect(linkGenerator.InvoiceCheckoutLink(invoiceId, Request.GetRequestBaseUrl()));

    [NonAction]
    public IActionResult RedirectToSubscriberPortal(string portalId, string anchor = null)
        => RedirectToAction(nameof(UISubscriberPortalController.SubscriberPortal), "UISubscriberPortal", new { portalSessionId = portalId, anchor });

    [NonAction]
    public IActionResult RedirectToPlanCheckout(string planCheckoutId)
        => RedirectToAction(nameof(UIPlanCheckoutController.PlanCheckout), "UIPlanCheckout", new { planCheckoutId });

    [NonAction]
    public async Task<IActionResult> RedirectToPlanCheckoutPayment(string planCheckoutId, CancellationToken cancellationToken)
    {
        try
        {
            await SubsService.ProceedToSubscribe(planCheckoutId, cancellationToken);
        }
        catch (InvalidOperationException) { }
        catch (BitpayHttpException ex)
        {
            Logs.PayServer.LogWarning("Error occurred while creating invoice: {0}", ex.Message);
            TempData.SetStatusMessageModel(new StatusMessageModel
            {
                Message = StringLocalizer["The invoice could not be created. Please contact the merchant."],
                Severity = StatusMessageModel.StatusSeverity.Error,
                AllowDismiss = true
            });
            return RedirectToPlanCheckout(planCheckoutId);
        }

        await using var ctx = DbContextFactory.CreateContext();
        var checkout = await ctx.PlanCheckouts.GetCheckout(planCheckoutId);
        return checkout switch
        {
            { PlanStarted: true } when checkout.GetRedirectUrl() is string url => Redirect(url),
            { InvoiceId: { } invoiceId } => RedirectToInvoiceCheckout(invoiceId),
            _ => NotFound()
        };
    }
}
