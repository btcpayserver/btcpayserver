#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Blazor;
using BTCPayServer.Data;
using BTCPayServer.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using NBitcoin;
using NBitcoin.DataEncoders;

namespace BTCPayServer.Plugins.Impersonation;

public class UserLoginCodeService(IMemoryCache memoryCache)
{
    public static readonly TimeSpan ExpirationTime = TimeSpan.FromSeconds(60);

    private const string PendingLogin = "PendingLoginCode";
    private readonly Lock _lock = new();
    private readonly IHttpContextAccessor? _httpContextAccessor;

    public UserLoginCodeService(IMemoryCache memoryCache, IHttpContextAccessor httpContextAccessor)
        : this(memoryCache) => _httpContextAccessor = httpContextAccessor;

    public record Grant(string IssuerId, string IssuerStamp, string UserId, string UserStamp, DateTimeOffset Expires);

    [Obsolete("Use Generate(ApplicationUser issuer, ApplicationUser user) instead.")]
    public string Generate(string userId) => GenerateForRequest(userId).GetAwaiter().GetResult();

    private async Task<string> GenerateForRequest(string userId)
    {
        // Legacy plugins pass only the target ID. The issuer must come from the signed-in request.
        var context = _httpContextAccessor?.HttpContext
            ?? throw new InvalidOperationException("Login codes require an active request.");
        var services = context.RequestServices;
        var issuer = await services.GetRequiredService<CircuitUserRevalidator>().Revalidate(context.User);
        var authorization = services.GetRequiredService<IAuthorizationService>();
        var permission = new PolicyRequirement(ImpersonationPlugin.CanImpersonateUser);
        if (issuer is null || !(await authorization.AuthorizeAsync(context.User, userId, permission)).Succeeded)
            throw new UnauthorizedAccessException();

        var user = userId == issuer.Id
            ? issuer
            : await services.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(userId);
        return Generate(issuer, user ?? throw new InvalidOperationException("User not found."));
    }

    public string Generate(ApplicationUser issuer, ApplicationUser user)
    {
        var grant = new Grant(issuer.Id, issuer.SecurityStamp!, user.Id, user.SecurityStamp!, DateTimeOffset.UtcNow + ExpirationTime);
        return Store(grant, false);
    }

    private string Store(Grant grant, bool pending)
    {
        var code = Encoders.Hex.EncodeData(RandomUtils.GetBytes(20));
        memoryCache.Set((nameof(UserLoginCodeService), pending, code), grant, grant.Expires);
        return code;
    }

    public Grant? Redeem(string? code) => Take(code, false);

    public string BeginConfirmation(Grant grant, ISession session)
    {
        var confirmation = Store(grant, true);
        session.SetString(PendingLogin, confirmation);
        return confirmation;
    }

    public Grant? Confirm(string confirmation, ISession session)
    {
        // A different tab may have started a new login since the account was displayed.
        if (session.GetString(PendingLogin) != confirmation)
            return null;
        session.Remove(PendingLogin);
        return Take(confirmation, true);
    }

    private Grant? Take(string? code, bool pending)
    {
        if (code is not { Length: 40 })
            return null;
        var key = (nameof(UserLoginCodeService), pending, code);
        lock (_lock)
        {
            if (!memoryCache.TryGetValue(key, out Grant? grant))
                return null;
            memoryCache.Remove(key);
            return grant;
        }
    }
}
