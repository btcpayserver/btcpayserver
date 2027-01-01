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
    /// keys this code actually reads (never the values, and never the
    /// address) before parsing makes the lookup work for every casing.
    /// "req-" keys are lower-cased too, so an unknown required parameter
    /// still reaches the parser in the form it rejects, as the spec
    /// requires, whatever casing the link used.
    ///
    /// Every other key is passed through exactly as written. Unknown keys
    /// are not ours to rename: "foo=1&amp;FOO=2" named two distinct
    /// parameters before this normalization existed, and it still does.
    /// Scoped keys such as "bc-amount" are likewise not the singleton
    /// "amount" and keep their spelling.
    ///
    /// "amount", "label", "message" and "pop" are singletons: writing one
    /// twice, in any casing, is ambiguous (which amount would the payer
    /// mean?), so it is rejected instead of silently keeping one of them.
    /// For any other key the first occurrence wins and later repeats of
    /// the same key are dropped: BitcoinUrlBuilder stores parameters in a
    /// dictionary and rejects duplicates, so passing an exact repeat
    /// through would make the whole link fail over a parameter nothing
    /// here reads.
    /// </summary>
    public static class Bip21Uri
    {
        private static readonly HashSet<string> SingletonKeys = new(StringComparer.Ordinal)
        {
            "amount", "label", "message", "pop"
        };

        // The keys read by name downstream: the singletons above, plus
        // "payout", which the wallet send form looks up in
        // UnknownParameters. Only these are lower-cased.
        private static readonly HashSet<string> RecognizedKeys = new(StringComparer.Ordinal)
        {
            "amount", "label", "message", "pop", "payout"
        };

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

            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            var pairs = new List<string>();
            foreach (var pair in query.Split('&'))
            {
                if (pair.Length == 0)
                    continue;
                var equals = pair.IndexOf('=');
                var key = equals >= 0 ? pair.Substring(0, equals) : pair;
                var lowerKey = key.ToLowerInvariant();
                var normalizedKey = RecognizedKeys.Contains(lowerKey)
                    || lowerKey.StartsWith("req-", StringComparison.Ordinal)
                        ? lowerKey
                        : key;
                if (!seenKeys.Add(normalizedKey))
                {
                    if (SingletonKeys.Contains(normalizedKey))
                        throw new FormatException($"Duplicate '{normalizedKey}' parameter in BIP21 URI");
                    continue;
                }
                pairs.Add(equals >= 0 ? normalizedKey + pair.Substring(equals) : normalizedKey);
            }

            return uri.Substring(0, queryStart + 1) + string.Join("&", pairs) + fragment;
        }
    }
}
