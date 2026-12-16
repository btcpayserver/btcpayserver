#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Extensions;
using BTCPayServer.Client;
using BTCPayServer.Data;
using BTCPayServer.Payments;
using BTCPayServer.Payouts;
using BTCPayServer.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BTCPayServer.Security.Greenfield
{
    public class APIKeysAuthenticationHandler(
        APIKeyRepository apiKeyRepository,
        IOptionsMonitor<IdentityOptions> identityOptions,
        IOptionsMonitor<GreenfieldAuthenticationOptions> options,
        IOptions<MvcNewtonsoftJsonOptions> mvcOptions,
        ILoggerFactory logger,
        UrlEncoder encoder,
        UserService userService,
        UserManager<ApplicationUser> userManager)
        : GreenfieldAuthenticationHandler(options, logger, encoder, mvcOptions)
    {
        protected override Task HandleChallengeAsync(AuthenticationProperties properties)
        {
            // This one deserve some explanation...
            // Some routes have this authorization.
            // [Authorize(AuthenticationSchemes = AuthenticationSchemes.Cookie + "," + AuthenticationSchemes.Greenfield)]
            // This is meant for API routes that we wish to access by greenfield but also via the browser for documentation purpose (say /misc/rate-sources)
            // Now, if we aren't logged nor authenticated via greenfield, the AuthenticationHandlers get challenged.
            // The last handler to be challenged is the CookieAuthenticationHandler, which instruct to handle the challenge as a redirection to
            // the login page.
            // But this isn't what we want when we call the API programmatically, instead we want an error 401 with a JSON error message.
            // This hack modify a request's header to trick the CookieAuthenticationHandler to not do a redirection.
            if (!Request.Headers.Accept.Any(s => s != null && s.StartsWith("text/html", StringComparison.OrdinalIgnoreCase)))
                Request.Headers.XRequestedWith = new Microsoft.Extensions.Primitives.StringValues("XMLHttpRequest");
            return base.HandleChallengeAsync(properties);
        }

        protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Context.Request.HttpContext.GetAPIKey(out var apiKey) || string.IsNullOrEmpty(apiKey))
                return AuthenticateResult.NoResult();

            var key = await apiKeyRepository.GetKey(new APIKeyRepository.Selector.ByApiKey(apiKey), true);
            if (key is null || key.ExpiresAt is { } expiresAt && DateTimeOffset.UtcNow >= expiresAt)
                return Fail($"ApiKey authentication failed: Unknown API Key");
            var loggingContext = new UserService.CanLoginContext(key.User, baseUrl: Request.GetRequestBaseUrl());
            if (!await userService.CanLogin(loggingContext))
                return Fail($"ApiKey authentication failed: {loggingContext.Failures[0].Text.Value}");

            var blob = key.GetBlob();
            if (!APIKeyPathPolicy.TryParse(blob?.PathPolicy, out var pathPolicy, out _))
                return Fail("The API key path policy denies this request.");
            if (pathPolicy is not null && !AllowsRequest(pathPolicy))
                return Fail("The API key path policy denies this request.");
            var claims = new List<Claim> { new (identityOptions.CurrentValue.ClaimsIdentity.UserIdClaimType, key.UserId) };
            claims.Add(new Claim(GreenfieldConstants.ClaimTypes.APIKeyId, key.Id));
            claims.AddRange((await userManager.GetRolesAsync(key.User)).Select(s => new Claim(identityOptions.CurrentValue.ClaimsIdentity.RoleClaimType, s)));
            claims.AddRange(Permission.ToPermissions(blob?.Permissions ?? Array.Empty<string>()).Select(permission =>
                new Claim(GreenfieldConstants.ClaimTypes.Permission, permission.ToString())));
            return AuthenticateResult.Success(new AuthenticationTicket(
                new ClaimsPrincipal(new ClaimsIdentity(claims, GreenfieldConstants.AuthenticationType)),
                GreenfieldConstants.AuthenticationType));
        }

        private bool AllowsRequest(APIKeyPathPolicy policy)
        {
            if (Context.GetEndpoint()?.Metadata.GetMetadata<LegacyRouteAttribute>() is not null || !policy.Allows(Request))
                return false;

            if (!Request.Path.StartsWithSegments("/api/v1"))
                return true;

            // Invoice activation and payout processors both use "paymentMethod".
            var values = Request.RouteValues;
            var method = values["paymentMethod"] as string;
            var payment = values["paymentMethodId"] as string ?? (values["invoiceId"] is not null ? method : null);
            if (payment is not null)
                return payment.Equals(PaymentMethodId.TryParse(payment)?.ToString(), StringComparison.OrdinalIgnoreCase);

            var payout = values["payoutMethodId"] as string ?? method;
            return payout is null || payout.Equals(PayoutMethodId.TryParse(payout)?.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        AuthenticateResult Fail(string reason)
        {
            Context.Items.TryAdd(GreenfieldAuthenticationHandler.GreenfieldAuthFailureReason, reason);
            return AuthenticateResult.Fail(reason);
        }
    }
}
