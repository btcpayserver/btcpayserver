using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Threading.Tasks;
using BTCPayServer.Filters;
using BTCPayServer.Hosting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace BTCPayServer.Tests;

[Trait("Fast", "Fast")]
public class DisableUITests
{
    [Theory]
    [InlineData("UIPlugin", typeof(ProbeControllerBase), false)]
    [InlineData("uiplugin", typeof(ProbeControllerBase), false)]
    [InlineData("GreenfieldPlugin", typeof(ProbeController), true)]
    [InlineData("greenfieldplugin", typeof(ProbeController), true)]
    [InlineData("Plugin", typeof(ProbeController), false)]
    [InlineData("Plugin", typeof(ProbeControllerBase), true)]
    [InlineData("UIPlugin", typeof(MarkedController), false)]
    [InlineData("UIPlugin", typeof(AnonymousController), true)]
    [InlineData("UIPlugin", typeof(PublicController), true)]
    [InlineData("UIPlugin", typeof(DisabledController), false)]
    public async Task ClassifiesControllersAndAnonymousAccess(string name, Type type, bool allowed)
    {
        var context = CreateContext(name, type);
        var called = false;
        await CreateMiddleware(_ =>
        {
            called = true;
            return Task.CompletedTask;
        }).InvokeAsync(context);
        Assert.Equal(allowed, called);
        Assert.Equal(allowed ? 200 : 404, context.Response.StatusCode);
    }

    [Fact]
    public async Task AllowAnonymousOverridesControllerAuthorization()
    {
        var context = CreateContext("UIPlugin", typeof(ProbeController), nameof(ProbeController.Public));
        var called = false;
        await CreateMiddleware(_ =>
        {
            called = true;
            return Task.CompletedTask;
        }).InvokeAsync(context);
        Assert.True(called);
    }

    [Fact]
    public async Task NonControllerEndpointsPassThrough()
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(), "hub"));
        var called = false;
        await CreateMiddleware(_ =>
        {
            called = true;
            return Task.CompletedTask;
        }).InvokeAsync(context);
        Assert.True(called);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectionPrecedesChallengesAndDoesNotReExecuteErrorPages(bool authenticated)
    {
        await using var services = new ServiceCollection().AddLogging().AddRouting().AddAuthorization().BuildServiceProvider();
        var app = new ApplicationBuilder(services);
        var passes = 0;
        app.Use(async (context, next) =>
        {
            passes++;
            await next(context);
        });
        app.UseStatusCodePagesWithReExecute("/errors/{0}");
        app.UseMiddleware<DisableUIMiddleware>();
        app.Run(context => throw new InvalidOperationException("Authentication or MVC must not run."));
        var request = CreateContext("UIPlugin", typeof(ProbeController));
        request.RequestServices = services;
        request.Request.Method = "POST";
        request.Request.Headers.Accept = "text/html";
        request.Response.Body = new MemoryStream();
        if (authenticated)
            request.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.Role, "ServerAdmin")], "cookie"));

        await app.Build()(request);

        Assert.Equal(404, request.Response.StatusCode);
        Assert.Equal(0, request.Response.Body.Length);
        Assert.False(request.Response.Headers.ContainsKey("Location"));
        Assert.Equal(1, passes);
    }

    [Theory]
    [InlineData(nameof(ProbeController.Disabled))]
    [InlineData(nameof(ProbeController.Localized))]
    public async Task DisableableUIAndAuthorizationAreNotBypassedByOtherMarkers(string method)
    {
        var context = CreateContext("UIPlugin", typeof(ProbeController), method);
        await CreateMiddleware(_ => throw new InvalidOperationException("Disabled action was reached."))
            .InvokeAsync(context);
        Assert.Equal(404, context.Response.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HonorsFallbackPolicyUnlessAnonymousIsExplicit(bool allowAnonymous)
    {
        var context = CreateContext("UIPlugin", allowAnonymous ? typeof(AnonymousController) : typeof(PublicController));
        var called = false;
        await CreateMiddleware(_ =>
        {
            called = true;
            return Task.CompletedTask;
        }, new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()).InvokeAsync(context);
        Assert.Equal(allowAnonymous, called);
        Assert.Equal(allowAnonymous ? 200 : 404, context.Response.StatusCode);
    }

    [Fact]
    public async Task HonorsEndpointAuthorizationPolicyMetadata()
    {
        var context = CreateContext("UIPlugin", typeof(PublicController));
        var endpoint = context.GetEndpoint()!;
        context.SetEndpoint(new Endpoint(endpoint.RequestDelegate,
            new EndpointMetadataCollection(endpoint.Metadata.Append(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())),
            endpoint.DisplayName));
        await CreateMiddleware(_ => throw new InvalidOperationException("Protected action was reached.")).InvokeAsync(context);
        Assert.Equal(404, context.Response.StatusCode);
    }

    private static DisableUIMiddleware CreateMiddleware(RequestDelegate next, AuthorizationPolicy fallbackPolicy = null)
    {
        return new DisableUIMiddleware(next,
            new DefaultAuthorizationPolicyProvider(Options.Create(new AuthorizationOptions { FallbackPolicy = fallbackPolicy })));
    }

    private static DefaultHttpContext CreateContext(string name, Type type, string method = "Index")
    {
        var action = new ControllerActionDescriptor
        {
            ControllerName = name,
            ControllerTypeInfo = type.GetTypeInfo(),
            MethodInfo = type.GetMethod(method)
        };
        var context = new DefaultHttpContext();
        var metadata = type.GetCustomAttributes(true).Concat(action.MethodInfo!.GetCustomAttributes(true)).Append(action);
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(metadata), name));
        return context;
    }

    [NonController]
    [Authorize]
    public class ProbeControllerBase : ControllerBase
    {
        public void Index() { }
    }

    [NonController]
    [Authorize]
    public class ProbeController : Controller
    {
        public void Index() { }

        [AllowAnonymous]
        public void Public() { }

        [AllowAnonymous]
        [DisableableUI]
        public void Disabled() { }

        [Storefront]
        public void Localized() { }
    }

    [Storefront]
    public class MarkedController : ProbeController;
    [AllowAnonymous]
    public class AnonymousController : ProbeController;
    [NonController]
    public class PublicController : Controller
    {
        public void Index() { }
    }
    [AllowAnonymous]
    [DisableableUI]
    public class DisabledController : PublicController;
}
