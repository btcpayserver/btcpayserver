#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Invoices = BTCPayServer.Controllers.Greenfield.GreenfieldInvoiceController;
using PaymentRequests = BTCPayServer.Controllers.Greenfield.GreenfieldPaymentRequestsController;
using PullPayments = BTCPayServer.Controllers.Greenfield.GreenfieldPullPaymentController;
using Rates = BTCPayServer.Controllers.GreenField.GreenfieldStoreRateConfigurationController;
using Webhooks = BTCPayServer.Plugins.Webhooks.Controllers.GreenfieldStoreWebhooksController;

namespace BTCPayServer.Security.Greenfield;

public class APIKeyPathResolver(RouteStoreResolver routeStoreResolver)
{
    // A null result means an alias could not be resolved safely.
    public async Task<IReadOnlyList<string>?> Resolve(HttpContext context)
    {
        string[] paths = [context.Request.Path.Value ?? "/"];
        if (context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>() is not { } action)
            return paths;

        string? Value(string name) => context.Request.RouteValues.TryGetValue(name, out var value) ? value as string : null;
        var controller = action.ControllerTypeInfo.AsType();
        var operation = (action.MethodInfo.Name, context.Request.Method.ToUpperInvariant());
        // Compatibility only: new API operations must not introduce route aliases.
        string?[]? segments = controller switch
        {
            var type when type == typeof(Invoices) => operation switch
            {
                (nameof(Invoices.GetInvoice), "GET") or
                (nameof(Invoices.UpdateInvoice), "PUT") or
                (nameof(Invoices.ArchiveInvoice), "DELETE") => ["invoices", Value("invoiceId")],
                (nameof(Invoices.MarkInvoiceStatus), "POST") => ["invoices", Value("invoiceId"), "status"],
                (nameof(Invoices.UnarchiveInvoice), "POST") => ["invoices", Value("invoiceId"), "unarchive"],
                (nameof(Invoices.GetInvoicePaymentMethods), "GET") => ["invoices", Value("invoiceId"), "payment-methods"],
                (nameof(Invoices.ActivateInvoicePaymentMethod), "POST") => ["invoices", Value("invoiceId"), "payment-methods", Value("paymentMethod"), "activate"],
                (nameof(Invoices.RefundInvoice), "POST") => ["invoices", Value("invoiceId"), "refund"],
                (nameof(Invoices.GetInvoiceRefundTriggerData), "GET") => ["invoices", Value("invoiceId"), "refund", Value("paymentMethodId")],
                _ => null
            },
            var type when type == typeof(PaymentRequests) => operation switch
            {
                (nameof(PaymentRequests.GetPaymentRequest), "GET") or
                (nameof(PaymentRequests.CreateOrUpdatePaymentRequest), "PUT") or
                (nameof(PaymentRequests.ArchivePaymentRequest), "DELETE") => ["payment-requests", Value("paymentRequestId")],
                (nameof(PaymentRequests.PayPaymentRequest), "POST") => ["payment-requests", Value("paymentRequestId"), "pay"],
                _ => null
            },
            var type when type == typeof(PullPayments) => operation switch
            {
                (nameof(PullPayments.ArchivePullPayment), "DELETE") => ["pull-payments", Value("pullPaymentId")],
                (nameof(PullPayments.GetStorePayout), "GET") or
                (nameof(PullPayments.ApprovePayout), "POST") or
                (nameof(PullPayments.CancelPayout), "DELETE") => ["payouts", Value("payoutId")],
                (nameof(PullPayments.MarkPayoutPaid), "POST") => ["payouts", Value("payoutId"), "mark-paid"],
                (nameof(PullPayments.MarkPayout), "POST") => ["payouts", Value("payoutId"), "mark"],
                _ => null
            },
            var type when type == typeof(Webhooks) => operation switch
            {
                (nameof(Webhooks.ListWebhooks), "GET") when Value("webhookId") is not null => ["webhooks", Value("webhookId")],
                (nameof(Webhooks.UpdateWebhook), "PUT") or
                (nameof(Webhooks.DeleteWebhook), "DELETE") => ["webhooks", Value("webhookId")],
                (nameof(Webhooks.ListDeliveries), "GET") => Value("deliveryId") is { } deliveryId
                    ? ["webhooks", Value("webhookId"), "deliveries", deliveryId]
                    : ["webhooks", Value("webhookId"), "deliveries"],
                (nameof(Webhooks.RedeliverWebhook), "POST") => ["webhooks", Value("webhookId"), "deliveries", Value("deliveryId"), "redeliver"],
                (nameof(Webhooks.GetDeliveryRequest), "GET") => ["webhooks", Value("webhookId"), "deliveries", Value("deliveryId"), "request"],
                _ => null
            },
            var type when type == typeof(Rates) => operation switch
            {
                (nameof(Rates.GetStoreRateConfiguration), "GET") or
                (nameof(Rates.UpdateStoreRateConfiguration), "PUT") => ["rates", "configuration"],
                _ => null
            },
            _ => null
        };
        if (segments is null)
            return paths;
        if (segments.Any(string.IsNullOrEmpty) ||
            // Resolve the owner even when storeId is supplied, so it cannot name a different store.
            await routeStoreResolver.Resolve(context.GetRouteData()) is not RouteStoreResolver.Resolution.Resolved resolved)
            return null;
        // Match decoded paths, just like Request.Path, rather than URL-encoding route values.
        var resourcePath = string.Join('/', segments);
        var storePath = $"/api/v1/stores/{resolved.StoreId}/{resourcePath}";
        return controller == typeof(Rates)
            ? [paths[0], storePath, $"{storePath}/primary"]
            : [paths[0], $"/api/v1/{resourcePath}", storePath];
    }
}
