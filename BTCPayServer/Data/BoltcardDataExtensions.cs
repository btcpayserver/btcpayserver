#nullable enable
using BTCPayServer.Client.Models;
using BTCPayServer.Data;
using BTCPayServer.NTag424;
using Dapper;
using Microsoft.EntityFrameworkCore;
using NBitcoin.DataEncoders;
using System;
using System.Threading.Tasks;

namespace BTCPayServer;
public static class BoltcardDataExtensions
{
    // Keep the original signature for plugins compiled against earlier versions.
    public static async Task<int> LinkBoltcardToPullPayment(this ApplicationDbContextFactory dbContextFactory, string pullPaymentId, IssuerKey issuerKey, byte[] uid, OnExistingBehavior? onExisting = null)
    {
        if (onExisting is not (null or OnExistingBehavior.UpdateVersion))
            throw new ArgumentException("Use TryResetBoltcard to reset a card.", nameof(onExisting));
        return await dbContextFactory.TryLinkBoltcardToPullPayment(pullPaymentId, issuerKey, uid)
               ?? throw new InvalidOperationException("This card is registered on a different pull payment");
    }

    public static async Task<int?> TryLinkBoltcardToPullPayment(this ApplicationDbContextFactory dbContextFactory, string pullPaymentId, IssuerKey issuerKey, byte[] uid, bool updateVersion = true)
    {
        using var ctx = dbContextFactory.CreateContext();
        var conn = ctx.Database.GetDbConnection();
        // Consume reset authorization in the same statement that changes the binding.
        return await conn.QuerySingleOrDefaultAsync<int?>("""
            INSERT INTO boltcards (id, ppid) VALUES (@id, @ppid)
            ON CONFLICT (id) DO UPDATE
            SET ppid = excluded.ppid, version = boltcards.version + 1, counter = 0, can_reprogram = false
            WHERE boltcards.ppid IS NULL
               OR (@updateVersion AND (boltcards.ppid = excluded.ppid OR boltcards.can_reprogram))
            RETURNING version
            """, new { id = GetId(issuerKey, uid), ppid = pullPaymentId, updateVersion });
    }

    public static async Task<(BoltcardKeys Keys, int Version)?> TryResetBoltcard(this ApplicationDbContextFactory dbContextFactory,
        IssuerKey issuerKey, BoltcardRegistration registration, BoltcardPICCData picc, string c)
    {
        if (registration.PullPaymentId is not { } ppid || GetId(issuerKey, picc.Uid) != registration.Id)
            return null;

        // Interrupted programming can leave the card behind the registered version.
        for (var version = registration.Version; version >= Math.Max(0, registration.Version - 5); version--)
        {
            var cardKey = issuerKey.CreatePullPaymentCardKey(picc.Uid, version, ppid);
            if (!cardKey.CheckSunMac(c, picc))
                continue;

            // The programmer may never complete the wipe. Keep the binding and counter for payments and retries.
            using var ctx = dbContextFactory.CreateContext();
            var conn = ctx.Database.GetDbConnection();
            var updated = await conn.ExecuteAsync("""
                UPDATE boltcards SET can_reprogram = true
                WHERE id = @Id AND ppid = @ppid AND version = @Version
                """, new { registration.Id, ppid, registration.Version });
            return updated == 1 ? (cardKey.DeriveBoltcardKeys(issuerKey), version) : null;
        }
        return null;
    }

    static string GetId(IssuerKey issuerKey, byte[] uid) => Encoders.Hex.EncodeData(issuerKey.GetId(uid));
    public record BoltcardRegistration(string? PullPaymentId, string Id, byte[] UId, int Version, int Counter)
    {
        public bool CanReprogram { get; init; }
    }
    public static async Task<BoltcardRegistration?> GetBoltcardRegistration(this ApplicationDbContextFactory dbContextFactory, IssuerKey issuerKey, BoltcardPICCData piccData, bool updateCounter)
    {
        using var ctx = dbContextFactory.CreateContext();
        var conn = ctx.Database.GetDbConnection();
        var query = updateCounter ? "UPDATE boltcards SET counter=@counter WHERE id=@id AND counter < @counter RETURNING ppid, id, version, counter, can_reprogram"
                                  : "SELECT ppid, id, version, counter, can_reprogram FROM boltcards WHERE id=@id AND counter < @counter";
        var res = await conn.QueryFirstOrDefaultAsync(query, new { id = GetId(issuerKey, piccData.Uid), counter = piccData.Counter });
        if (res is null)
            return null;
        return new BoltcardRegistration(res.ppid, res.id, piccData.Uid, res.version, res.counter) { CanReprogram = res.can_reprogram };
    }
    public static Task<BoltcardRegistration?> GetBoltcardRegistration(this ApplicationDbContextFactory dbContextFactory, IssuerKey issuerKey, byte[] uid)
    {
        var data = new BoltcardPICCData(uid, int.MaxValue);
        return GetBoltcardRegistration(dbContextFactory, issuerKey, data, false);
    }

    public static async Task<bool> TryUpdateBoltcardCounter(this ApplicationDbContextFactory dbContextFactory, BoltcardRegistration registration, int counter)
    {
        using var ctx = dbContextFactory.CreateContext();
        var conn = ctx.Database.GetDbConnection();
        return await conn.ExecuteAsync("UPDATE boltcards SET counter=@counter WHERE id=@id AND version=@version AND ppid=@ppid AND counter < @counter", new
        {
            id = registration.Id,
            version = registration.Version,
            ppid = registration.PullPaymentId,
            counter
        }) == 1;
    }
}
