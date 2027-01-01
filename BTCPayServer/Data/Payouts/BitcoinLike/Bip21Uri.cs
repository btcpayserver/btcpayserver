#nullable enable
using System;
using System.Collections.Generic;
using NBitcoin;
using NBitcoin.Payment;

namespace BTCPayServer.Data
{
    /// <summary>
    /// BIP 321 (which supersedes BIP 21) says query parameter keys are
    /// case-insensitive, and all-uppercase URIs are common in QR codes.
    /// NBitcoin's <see cref="BitcoinUrlBuilder"/> stores keys exactly as
    /// written and looks up "amount", "label" and "message" case-sensitively,
    /// so "?AMOUNT=0.5" would silently drop the amount. Lower-casing the
    /// keys (never the values, and never the address) before parsing makes
    /// the lookup work for every casing. Unknown "req-" keys still reach
    /// the parser, which rejects the URI as the spec requires.
    /// </summary>
    public static class Bip21Uri
    {
        public static BitcoinUrlBuilder Parse(string uri, Network network)
        {
            return new BitcoinUrlBuilder(NormalizeQueryKeys(uri), network);
        }

        public static string NormalizeQueryKeys(string uri)
        {
            var queryStart = uri.IndexOf('?');
            if (queryStart < 0 || queryStart == uri.Length - 1)
                return uri;

            var fragmentStart = uri.IndexOf('#', queryStart);
            var query = fragmentStart >= 0
                ? uri.Substring(queryStart + 1, fragmentStart - queryStart - 1)
                : uri.Substring(queryStart + 1);
            var fragment = fragmentStart >= 0 ? uri.Substring(fragmentStart) : string.Empty;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var pairs = new List<string>();
            foreach (var pair in query.Split('&'))
            {
                if (pair.Length == 0)
                    continue;
                var equals = pair.IndexOf('=');
                var key = equals >= 0 ? pair.Substring(0, equals) : pair;
                var normalizedKey = key.ToLowerInvariant();
                // "AMOUNT=0.5&amount=0.6" is one parameter written twice;
                // keep the first, as a case-insensitive reader would.
                if (!seen.Add(normalizedKey))
                    continue;
                pairs.Add(equals >= 0 ? normalizedKey + pair.Substring(equals) : normalizedKey);
            }

            return uri.Substring(0, queryStart + 1) + string.Join("&", pairs) + fragment;
        }
    }
}
