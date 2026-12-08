using System;
using System.Reflection;
using System.Threading.Tasks;
using BTCPayServer.Controllers.Greenfield;
using BTCPayServer.Controllers.GreenField;
using BTCPayServer.Plugins.Webhooks.Controllers;
using BTCPayServer.Security;
using BTCPayServer.Security.Greenfield;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace BTCPayServer.Tests;

public class APIKeyPathResolverTests
{
    [Theory]
    [InlineData("POST")]
    [InlineData("post")]
    [InlineData("PoSt")]
    public async Task AliasesPreserveDecodedResourceAndOperationSegments(string method)
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var resolver = new APIKeyPathResolver(new RouteStoreResolver([], null, cache));
        var context = Context(typeof(GreenfieldInvoiceController), nameof(GreenfieldInvoiceController.ActivateInvoicePaymentMethod), method);
        context.Request.Path = "/api/v1/stores/store1/invoices/inv-é/payment-methods/BTC-LN/activate";
        context.Request.RouteValues["invoiceId"] = "inv-é";
        context.Request.RouteValues["paymentMethod"] = "BTC-LN";
        context.Request.PathBase = "/deployment";
        context.Request.QueryString = new QueryString("?paymentMethod=ignored");

        Assert.Equal(new[]
        {
            context.Request.Path.Value,
            "/api/v1/invoices/inv-é/payment-methods/BTC-LN/activate",
            "/api/v1/stores/store1/invoices/inv-é/payment-methods/BTC-LN/activate"
        }, await resolver.Resolve(context));
    }

    [Theory]
    [InlineData(typeof(GreenfieldInvoiceController), nameof(GreenfieldInvoiceController.GetInvoice), "HEAD")]
    [InlineData(typeof(GreenfieldPaymentRequestsController), nameof(GreenfieldPaymentRequestsController.CreateOrUpdatePaymentRequest), "POST")]
    [InlineData(typeof(GreenfieldPullPaymentController), nameof(GreenfieldPullPaymentController.GetPullPayment), "GET")]
    [InlineData(typeof(GreenfieldStoreRateConfigurationController), nameof(GreenfieldStoreRateConfigurationController.GetStoreFallbackRateConfiguration), "GET")]
    public async Task UnmappedOperationsDoNotGainAliases(Type controller, string action, string method)
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var resolver = new APIKeyPathResolver(new RouteStoreResolver([], null, cache));
        var context = Context(controller, action, method);
        // Resource identifiers alone must not cause store aliases to be invented.
        context.Request.RouteValues["invoiceId"] = "invoice1";
        context.Request.RouteValues["paymentRequestId"] = "request1";
        context.Request.RouteValues["pullPaymentId"] = "pull1";
        Assert.Equal(new[] { context.Request.Path.Value }, await resolver.Resolve(context));
    }

    [Fact]
    public async Task DeliveryItemDoesNotBecomeACollectionAlias()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var resolver = new APIKeyPathResolver(new RouteStoreResolver([], null, cache));
        var context = Context(typeof(GreenfieldStoreWebhooksController), nameof(GreenfieldStoreWebhooksController.ListDeliveries), "GET");
        context.Request.Path = "/api/v1/stores/store1/webhooks/hook1/deliveries/delivery1";
        context.Request.RouteValues["webhookId"] = "hook1";
        context.Request.RouteValues["deliveryId"] = "delivery1";

        var paths = await resolver.Resolve(context);
        Assert.Contains("/api/v1/webhooks/hook1/deliveries/delivery1", paths);
        Assert.DoesNotContain("/api/v1/webhooks/hook1/deliveries", paths);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingAliasValuesFailClosed(bool missingStore)
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var resolver = new APIKeyPathResolver(new RouteStoreResolver([], null, cache));
        var context = Context(typeof(GreenfieldInvoiceController), nameof(GreenfieldInvoiceController.GetInvoiceRefundTriggerData), "GET");
        context.Request.RouteValues["invoiceId"] = "invoice1";
        if (missingStore)
        {
            context.Request.RouteValues.Remove("storeId");
            context.Request.RouteValues["paymentMethodId"] = "BTC";
        }
        Assert.Null(await resolver.Resolve(context));
    }

    private static HttpContext Context(Type controller, string action, string method)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = "/requested";
        context.Request.RouteValues["storeId"] = "store1";
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new ControllerActionDescriptor
        {
            ControllerTypeInfo = controller.GetTypeInfo(),
            MethodInfo = controller.GetMethod(action)
        }), "test"));
        return context;
    }
}
