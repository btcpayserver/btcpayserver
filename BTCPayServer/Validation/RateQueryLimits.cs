#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace BTCPayServer;

internal static class RateQueryLimits
{
    public const int MaxPairs = 50;
    public const int MaxLength = 32768;
    public const string ErrorMessage = "At most {0} currency pairs and {1} characters are allowed";

    public static string Error => string.Format(CultureInfo.InvariantCulture, ErrorMessage, MaxPairs, MaxLength);

    public static bool IsExceeded(string? query) =>
        query?.Length > MaxLength || query.AsSpan().Count(',') >= MaxPairs;

    public static bool IsExceeded(IEnumerable<string>? pairs)
    {
        var count = 0;
        long length = 0;
        foreach (var pair in pairs ?? [])
        {
            length += pair?.Length ?? 0;
            if (++count > MaxPairs || length > MaxLength)
                return true;
        }
        return false;
    }
}
