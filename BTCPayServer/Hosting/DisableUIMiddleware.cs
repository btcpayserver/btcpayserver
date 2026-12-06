using System.Linq;
using System.Threading.Tasks;
using BTCPayServer.Filters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace BTCPayServer.Hosting;

public class DisableUIMiddleware(RequestDelegate next, IAuthorizationPolicyProvider policyProvider)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!await ShouldDisableAsync(context.GetEndpoint()))
        {
            await next(context);
            return;
        }

        // Do not let status-code pages turn this into an HTML error or re-execute MVC.
        if (context.Features.Get<IStatusCodePagesFeature>() is { } statusCodePages)
            statusCodePages.Enabled = false;
        context.Response.StatusCode = StatusCodes.Status404NotFound;
    }

    private async Task<bool> ShouldDisableAsync(Endpoint endpoint)
    {
        var action = endpoint?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (action?.IsUI() is not true)
            return false;

        var metadata = endpoint.Metadata;
        if (metadata.GetMetadata<DisableableUIAttribute>() is not null)
            return true;

        var filters = action.FilterDescriptors;
        var allowsAnonymous = metadata.GetMetadata<IAllowAnonymous>() is not null
            || filters?.Any(f => f.Filter is IAllowAnonymousFilter) is true;

        return !allowsAnonymous
            && (metadata.GetMetadata<IAuthorizeData>() is not null
                || metadata.GetMetadata<AuthorizationPolicy>() is not null
                || filters?.Any(f => f.Filter is AuthorizeFilter) is true
                || await policyProvider.GetFallbackPolicyAsync() is not null);
    }
}
