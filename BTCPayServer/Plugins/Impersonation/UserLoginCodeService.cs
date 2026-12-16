#nullable enable
using System;
using System.Threading;
using BTCPayServer.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using NBitcoin;
using NBitcoin.DataEncoders;

namespace BTCPayServer.Plugins.Impersonation;

public class UserLoginCodeService(IMemoryCache memoryCache)
{
    public static readonly TimeSpan ExpirationTime = TimeSpan.FromSeconds(60);

    private const string PendingLogin = "PendingLoginCode";
    private readonly Lock _lock = new();

    public record Grant(string IssuerId, string IssuerStamp, string UserId, string UserStamp, DateTimeOffset Expires);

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
