#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Template;

namespace BTCPayServer.Security.Greenfield;

public class APIKeyPathResolver(
    EndpointDataSource endpointDataSource,
    TemplateBinderFactory templateBinderFactory,
    RouteStoreResolver routeStoreResolver)
{
    // A null result means an alias could not be resolved safely.
    public async Task<IReadOnlyList<string>?> Resolve(HttpContext context)
    {
        var endpoint = context.GetEndpoint();
        List<string> paths = [context.Request.Path.Value ?? "/"];
        if (endpoint is not RouteEndpoint current ||
            endpoint.Metadata.GetMetadata<ControllerActionDescriptor>() is not { } action)
            return paths;

        var values = new RouteValueDictionary(context.Request.RouteValues);
        var resourceParameters = ResourceParameters(current);
        var aliases = endpointDataSource.Endpoints.OfType<RouteEndpoint>()
            .Where(candidate =>
                candidate != current &&
                candidate.Metadata.GetMetadata<ControllerActionDescriptor>() is { } candidateAction &&
                candidateAction.MethodInfo == action.MethodInfo &&
                candidateAction.ControllerTypeInfo == action.ControllerTypeInfo &&
                (candidate.Metadata.GetMetadata<HttpMethodMetadata>() is not { HttpMethods.Count: > 0 } methods ||
                 methods.HttpMethods.Contains(context.Request.Method, StringComparer.OrdinalIgnoreCase)) &&
                resourceParameters.SetEquals(ResourceParameters(candidate)) &&
                // An optional identifier on the current route may be required by an item-only route.
                candidate.RoutePattern.Parameters.All(parameter =>
                    IsStoreId(parameter.Name) || parameter.IsOptional || parameter.Default is not null ||
                    values.TryGetValue(parameter.Name, out var value) && !string.IsNullOrEmpty(value?.ToString())))
            .ToArray();
        if (aliases.Length == 0)
            return paths;
        if (aliases.Append(current).Any(alias => alias.RoutePattern.Parameters.Any(parameter => IsStoreId(parameter.Name))))
        {
            // Resolve the owner even when storeId is supplied, so it cannot name a different store.
            if (await routeStoreResolver.Resolve(context.GetRouteData()) is not RouteStoreResolver.Resolution.Resolved resolved)
                return null;
            values["storeId"] = resolved.StoreId;
        }

        foreach (var alias in aliases)
        {
            // Pass only path parameters; unused values would otherwise become a query string.
            var aliasValues = new RouteValueDictionary();
            foreach (var parameter in alias.RoutePattern.Parameters)
            {
                if (values.TryGetValue(parameter.Name, out var value))
                    aliasValues[parameter.Name] = value;
            }
            var binder = templateBinderFactory.Create(alias.RoutePattern);
            var result = binder.GetValues(null, aliasValues);
            if (result is null)
                return null;
            if (!binder.TryProcessConstraints(context, result.CombinedValues, out _, out _))
                continue;
            if (binder.BindValues(result.AcceptedValues) is not { } path)
                return null;
            paths.Add(PathString.FromUriComponent(path).Value ?? "/");
        }
        return paths;
    }

    private static bool IsStoreId(string name) => name.Equals("storeId", StringComparison.OrdinalIgnoreCase);

    private static HashSet<string> ResourceParameters(RouteEndpoint endpoint)
        => endpoint.RoutePattern.Parameters.Select(parameter => parameter.Name)
            .Where(name => !IsStoreId(name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
