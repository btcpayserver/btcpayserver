#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace BTCPayServer.Security.Greenfield;

public sealed class APIKeyPathPolicy
{
    private sealed record Rule(bool Allow, string[] Methods, string[] Segments, bool Recursive);
    private readonly List<Rule> _rules = new();
    private bool _defaultAllow;

    public static bool TryParse(string? text, out APIKeyPathPolicy? policy, out string? error)
    {
        policy = null;
        error = null;
        if (string.IsNullOrWhiteSpace(text))
            return true;

        var result = new APIKeyPathPolicy();
        var hasDefault = false;
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var parts = lines[i].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                continue;
            string? failure = null;
            if (hasDefault)
                failure = "DEFAULT must be the final nonblank line.";
            else if (parts[0] == "DEFAULT")
            {
                if (parts.Length != 2 || parts[1] is not ("ALLOW" or "DENY"))
                    failure = "Expected DEFAULT ALLOW or DEFAULT DENY.";
                else
                {
                    hasDefault = true;
                    result._defaultAllow = parts[1] == "ALLOW";
                }
            }
            else if (parts.Length != 3 || parts[0] is not ("ALLOW" or "DENY"))
                failure = "Expected ALLOW or DENY, methods, and a path pattern.";
            else
            {
                var methods = parts[1].Split(',');
                var path = parts[2];
                var segments = GetSegments(path);
                if (parts[1] != "*" && methods.Any(m => m.Length == 0 || m.Any(c => c is < 'A' or > 'Z')))
                    failure = "Use uppercase HTTP methods separated by commas, or * for all methods.";
                else if (!path.StartsWith('/') || HasAmbiguousPath(path) ||
                         path.IndexOfAny(['?', '#', '%']) >= 0 ||
                         segments.Where((s, index) => s.Contains('*') &&
                             s != "*" && !(s == "**" && index == segments.Length - 1)).Any())
                    failure = "Use an absolute path with whole-segment * or a terminal /**.";
                else
                {
                    var recursive = segments.LastOrDefault() == "**";
                    result._rules.Add(new Rule(parts[0] == "ALLOW", methods,
                        recursive ? segments[..^1] : segments, recursive));
                }
            }
            if (failure is not null)
            {
                error = $"Line {i + 1}: {failure}";
                return false;
            }
        }
        if (!hasDefault)
        {
            error = $"Line {lines.Length}: A final DEFAULT ALLOW or DEFAULT DENY is required.";
            return false;
        }
        policy = result;
        return true;
    }

    public bool Allows(HttpRequest request, IReadOnlyList<string>? equivalentPaths = null)
    {
        var rawPath = request.HttpContext.Features.Get<IHttpRequestFeature>()?.RawTarget?.Split('?')[0];
        if (rawPath is not null &&
            (rawPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
             rawPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            // Do not use Uri here: canonicalization could hide ambiguous path segments.
            var pathStart = rawPath.IndexOf('/', rawPath.IndexOf("://", StringComparison.Ordinal) + 3);
            rawPath = pathStart < 0 ? "/" : rawPath[pathStart..];
        }
        return (rawPath is null || !HasAmbiguousPath(rawPath)) &&
               Allows(request.Method, equivalentPaths is null
                   ? [request.Path.Value ?? "/"]
                   : new[] { request.Path.Value ?? "/" }.Concat(equivalentPaths).ToArray());
    }

    public bool Allows(string method, string path)
        => Allows(method, new[] { path });

    public bool Allows(string method, IReadOnlyList<string> paths)
    {
        // Match routing's case-insensitive verbs without folding non-ASCII characters into valid methods.
        if (string.IsNullOrEmpty(method) || method.Any(c => !char.IsAsciiLetter(c)) ||
            paths.Count == 0 || paths.Any(HasAmbiguousPath))
            return false;
        method = method.ToUpperInvariant();
        var pathsSegments = paths.Select(GetSegments).ToArray();
        // Rule order takes precedence over alias order; DEFAULT applies only if none match.
        foreach (var rule in _rules)
        {
            if (rule.Methods[0] != "*" && !rule.Methods.Contains(method, StringComparer.Ordinal))
                continue;
            if (pathsSegments.Any(segments =>
                    (rule.Recursive ? segments.Length >= rule.Segments.Length : segments.Length == rule.Segments.Length) &&
                    !rule.Segments.Where((s, i) => s != "*" &&
                        !s.Equals(segments[i], StringComparison.OrdinalIgnoreCase)).Any()))
                return rule.Allow;
        }
        return _defaultAllow;
    }

    // Inspect both Request.Path and the original target: servers may already have
    // decoded or removed dot segments before exposing the application-relative path.
    public static bool HasAmbiguousPath(string path)
    {
        return path.Contains("//", StringComparison.Ordinal) ||
               path.Any(c => c == '\\' || char.IsControl(c)) ||
               path.Split('/').Any(s => s is "." or "..") ||
               new[] { "%2f", "%5c", "%2e", "%25" }.Any(encoded =>
                   path.Contains(encoded, StringComparison.OrdinalIgnoreCase));
    }

    private static string[] GetSegments(string path)
        => path.TrimEnd('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
}
