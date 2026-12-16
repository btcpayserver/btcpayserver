#nullable enable
using BTCPayServer.Abstractions;
using BTCPayServer.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Microsoft.AspNetCore.Mvc;

public static class ImpersonationUrlHelperExtensions
{
    public static string LoginCodeLink(this LinkGenerator urlHelper, string loginCode, string? returnUrl, RequestBaseUrl requestBaseUrl)
    {
        return urlHelper.GetUriByAction(nameof(UIAccountController.LoginCode), "UIAccount", new { returnUrl },
            requestBaseUrl, new FragmentString($"#loginCode={loginCode}"));
    }
}
