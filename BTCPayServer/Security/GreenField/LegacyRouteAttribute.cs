using Microsoft.AspNetCore.Mvc.Routing;

namespace BTCPayServer.Security.Greenfield;

// Mark only the compatibility route, not the other selectors on the same action.
public sealed class LegacyRouteAttribute(string method, string template) : HttpMethodAttribute([method], template);
