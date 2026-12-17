#nullable enable
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.Routing.Template;
using Microsoft.Extensions.DependencyInjection;

namespace BTCPayServer.Security.Greenfield;

// Mark only the compatibility route, not the other selectors on the same action.
public sealed class LegacyRouteAttribute(string method, string template) : HttpMethodAttribute([method], template), IActionModelConvention
{
    public string? CanonicalRouteName { get; set; }

    void IActionModelConvention.Apply(ActionModel action)
    {
        var route = action.Selectors.Select(s => s.AttributeRouteModel)
            .Single(r => r?.Attribute is HttpMethodAttribute http and not LegacyRouteAttribute &&
                         http.HttpMethods.Contains(method) &&
                         (CanonicalRouteName is null || r.Name == CanonicalRouteName));
        var prefix = route!.IsAbsoluteTemplate ? null : action.Controller.Selectors.Single().AttributeRouteModel;
        var combined = AttributeRouteModel.CombineAttributeRouteModel(prefix, route);
        var legacy = action.Selectors.Single(s => s.AttributeRouteModel?.Attribute is LegacyRouteAttribute alias &&
                                                  alias.Template == Template && alias.HttpMethods.Contains(method));
        legacy.EndpointMetadata.Add(new CanonicalRoute(RoutePatternFactory.Parse(combined!.Template!)));
    }
}

internal sealed record CanonicalRoute(RoutePattern Pattern)
{
    internal string? GetCanonicalPath(HttpRequest request)
    {
        // Only bind canonical parameters so legacy-only values don't become a query string.
        var values = new RouteValueDictionary();
        foreach (var parameter in Pattern.Parameters)
            if (request.RouteValues.TryGetValue(parameter.Name, out var value))
                values.Add(parameter.Name, value);
        var binder = request.HttpContext.RequestServices.GetRequiredService<TemplateBinderFactory>().Create(Pattern);
        var path = binder.BindValues(values);
        return path is null ? null : PathString.FromUriComponent(path).Value;
    }
}
