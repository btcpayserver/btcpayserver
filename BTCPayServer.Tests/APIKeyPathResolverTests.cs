using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BTCPayServer.Security;
using BTCPayServer.Security.Greenfield;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.Routing.Template;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BTCPayServer.Tests;

public class APIKeyPathResolverTests
{
    [Fact]
    public async Task AliasesForTheSameControllerActionAndMethodAreExpanded()
    {
        using var services = new ServiceCollection().AddLogging().AddRouting().BuildServiceProvider();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var current = Endpoint("/resources/{id}", "GET");
        var alias = Endpoint("/legacy/{id}", "GET");
        var differentMethod = Endpoint("/create/{id}", "POST");
        var differentAction = Endpoint("/unrelated/{id}", "GET", nameof(UnrelatedAction));
        var differentController = Endpoint("/other-controller/{id}", "GET", controller: typeof(object));
        var resolver = new APIKeyPathResolver(
            new DefaultEndpointDataSource(current, alias, differentMethod, differentAction, differentController),
            services.GetRequiredService<TemplateBinderFactory>(),
            new RouteStoreResolver([], null, cache));
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/resources/tést";
        context.Request.RouteValues["id"] = "tést";
        context.Request.PathBase = "/deployment";
        context.Request.QueryString = new QueryString("?id=ignored");
        context.SetEndpoint(current);

        var paths = await resolver.Resolve(context);
        Assert.Contains("/legacy/tést", paths);
        Assert.DoesNotContain(paths, path => path.Contains("create", StringComparison.Ordinal) ||
                                            path.Contains("unrelated", StringComparison.Ordinal) ||
                                            path.Contains("other-controller", StringComparison.Ordinal) ||
                                            path.Contains("deployment", StringComparison.Ordinal) ||
                                            path.Contains('?'));
    }

    [Theory]
    [InlineData("/resources/{id}", "/resources/{id}/{filter}")]
    [InlineData("/resources/{id}/{filter}", "/resources/{id}")]
    [InlineData("/resources/{id}", "/other/{otherId}")]
    public async Task DifferentResourceSelectionsAreNotAliases(string currentTemplate, string otherTemplate)
    {
        using var services = new ServiceCollection().AddLogging().AddRouting().BuildServiceProvider();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var current = Endpoint(currentTemplate, "GET");
        var resolver = new APIKeyPathResolver(
            new DefaultEndpointDataSource(current, Endpoint(otherTemplate, "GET")),
            services.GetRequiredService<TemplateBinderFactory>(),
            new RouteStoreResolver([], null, cache));
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = currentTemplate.Replace("{id}", "123").Replace("{filter}", "BTC");
        context.Request.RouteValues["id"] = "123";
        context.Request.RouteValues["filter"] = "BTC";
        context.Request.RouteValues["otherId"] = "456";
        context.SetEndpoint(current);
        Assert.Equal(new[] { context.Request.Path.Value }, await resolver.Resolve(context));
    }

    [Theory]
    [InlineData("abc", false)]
    [InlineData("123", true)]
    public async Task AliasesMustAcceptTheResourceValues(string id, bool matches)
    {
        using var services = new ServiceCollection().AddLogging().AddRouting().BuildServiceProvider();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var current = Endpoint("/resources/{id}", "GET");
        var resolver = new APIKeyPathResolver(
            new DefaultEndpointDataSource(current, Endpoint("/numeric/{id:int}", "GET")),
            services.GetRequiredService<TemplateBinderFactory>(),
            new RouteStoreResolver([], null, cache));
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = $"/resources/{id}";
        context.Request.RouteValues["id"] = id;
        context.SetEndpoint(current);
        var paths = await resolver.Resolve(context);
        Assert.Equal(matches, paths.Contains($"/numeric/{id}"));
    }

    [Fact]
    public async Task UnresolvedStoreAliasFailsClosed()
    {
        using var services = new ServiceCollection().AddLogging().AddRouting().BuildServiceProvider();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var current = Endpoint("/resources/{id}", "GET");
        var resolver = new APIKeyPathResolver(
            new DefaultEndpointDataSource(current, Endpoint("/stores/{storeId}/resources/{id}", "GET")),
            services.GetRequiredService<TemplateBinderFactory>(),
            new RouteStoreResolver([], null, cache));
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/resources/123";
        context.Request.RouteValues["id"] = "123";
        context.SetEndpoint(current);
        Assert.Null(await resolver.Resolve(context));
    }

    private static RouteEndpoint Endpoint(string template, string method, string action = nameof(Handle), Type controller = null)
    {
        var builder = new RouteEndpointBuilder(_ => Task.CompletedTask, RoutePatternFactory.Parse(template), 0);
        builder.Metadata.Add(new ControllerActionDescriptor
        {
            MethodInfo = typeof(APIKeyPathResolverTests).GetMethod(action, BindingFlags.Static | BindingFlags.NonPublic),
            ControllerTypeInfo = (controller ?? typeof(APIKeyPathResolverTests)).GetTypeInfo()
        });
        builder.Metadata.Add(new HttpMethodMetadata([method]));
        return (RouteEndpoint)builder.Build();
    }

    private static void Handle() { }
    private static void UnrelatedAction() { }
}
