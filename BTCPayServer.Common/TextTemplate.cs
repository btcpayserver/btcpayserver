#nullable  enable
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace BTCPayServer;

public class TextTemplate(string template)
{
    public const int MaxUrlLength = 8192;
    const int MaxPathLength = 256;
    static readonly Regex _interpolationRegex = new Regex(@"\{([^{}]+)\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    static readonly Regex _pathRegex = new Regex("""^\$(?:\.[^\s.*()\[\]'"]+|\[[0-9]+\]|\['(?:[^'\\]|\\.)*'\]|\["(?:[^"\\]|\\.)*"\])*\s*\z""", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    public static TextTemplate CreateUrlTemplate(string template) =>
        new TextTemplate(template)
        {
            MaxTemplateLength = MaxUrlLength,
            MaxOutputLength = MaxUrlLength,
            NotFoundReplacement = path => $"{{{path}}}",
            ParsingErrorReplacement = path => $"{{{path}}}",
            EncodeFallbackReplacements = false,
            Encode = value => Uri.EscapeDataString(value.Value)
        };

    public Func<string, string> NotFoundReplacement { get; set; } = path => $"[NotFound({path})]";
    public Func<string, string> ParsingErrorReplacement { get; set; } = path => $"[ParsingError({path})]";

    public Func<(string Path, string Value), string> Encode { get; set; } = v => v.Value;
    public bool EncodeFallbackReplacements { get; set; } = true;
    public int? MaxTemplateLength { get; init; }
    public int? MaxOutputLength { get; init; }

    /// <summary>
    /// Shares a case-insensitive snapshot across templates. The snapshot is created on the first placeholder lookup.
    /// </summary>
    public sealed class TemplateModel(JObject model)
    {
        private JObject? _lowerCase;
        internal JObject LowerCase => _lowerCase ??= (JObject)ToLowerCase(model);
    }

    public string Render(JObject model) => Render(new TemplateModel(model));

    public string Render(TemplateModel model)
    {
        TryRender(model, out var result);
        return result;
    }

    public bool TryRender(JObject model, out string result) => TryRender(new TemplateModel(model), out result);

    public bool TryRender(TemplateModel model, out string result)
    {
        result = string.Empty;
        if (template.Length > MaxTemplateLength)
            return false;
        var builder = new StringBuilder(MaxOutputLength is int maxLength
            ? Math.Min(template.Length, maxLength)
            : template.Length);
        var offset = 0;
        foreach (Match match in _interpolationRegex.Matches(template))
        {
            var literalLength = match.Index - offset;
            if (ExceedsMaxOutputLength(builder.Length, literalLength))
                return false;
            builder.Append(template, offset, literalLength);

            var replacement = RenderMatch(model.LowerCase, match);
            if (ExceedsMaxOutputLength(builder.Length, replacement.Length))
                return false;
            builder.Append(replacement);
            offset = match.Index + match.Length;
        }

        var remainingLength = template.Length - offset;
        if (ExceedsMaxOutputLength(builder.Length, remainingLength))
            return false;
        builder.Append(template, offset, remainingLength);
        result = builder.ToString();
        return true;
    }

    private string RenderMatch(JObject model, Match match)
    {
        var path = match.Groups[1].Value;
        var initial = path;
        if (path.Length > MaxPathLength)
            return RenderFallback(initial, ParsingErrorReplacement);
        if (!path.StartsWith("$."))
            path = $"$.{path}";
        path = path.ToLowerInvariant();
        if (!_pathRegex.IsMatch(path))
            return RenderFallback(initial, ParsingErrorReplacement);
        try
        {
            var token = model.SelectToken(path);
            return token is null
                ? RenderFallback(initial, NotFoundReplacement)
                : Encode((initial, token.ToString()));
        }
        catch
        {
            return RenderFallback(initial, ParsingErrorReplacement);
        }
    }

    private bool ExceedsMaxOutputLength(int currentLength, int appendedLength) =>
        MaxOutputLength is int maxLength && (long)currentLength + appendedLength > maxLength;

    private string RenderFallback(string path, Func<string, string> replacement)
    {
        var value = replacement(path);
        return EncodeFallbackReplacements ? Encode((path, value)) : value;
    }

    public List<string> GetPaths(JObject model)
    {
        var paths = new List<List<string>>();
        GetAvailablePaths(model, paths, null);

        List<string> result = new List<string>();
        foreach (var path in paths)
        {
            StringBuilder builder = new StringBuilder();
            builder.Append('{');
            int i = 0;
            foreach (var p in path)
            {
                if (i != 0 && !p.StartsWith("["))
                    builder.Append('.');

                builder.Append(p);
                i++;
            }
            builder.Append('}');
            result.Add(builder.ToString());
        }
        return result;
    }

    private void GetAvailablePaths(JToken tok, List<List<string>> paths, List<string>? currentPath)
    {
        if (tok is JProperty prop)
        {
            if (currentPath is null)
            {
                currentPath = new List<string>();
            }
            currentPath.Add(prop.Name);
            GetAvailablePaths(prop.Value, paths, currentPath);
        }
        else if (tok is JValue)
        {
            if (currentPath is not null)
                paths.Add(currentPath);
        }
        if (tok is JObject obj)
        {
            foreach (var p in obj.Properties())
            {
                var newPath = currentPath is null ? new List<string>() : new List<string>(currentPath);
                GetAvailablePaths(p, paths, newPath);
            }
        }
        if (tok is JArray arr)
        {
            int i = 0;
            foreach (var tokChild in arr)
            {
                var newPath = currentPath is null ? new List<string>() : new List<string>(currentPath);
                newPath.Add($"[{i++}]");
                GetAvailablePaths(tokChild, paths, newPath);
            }
        }
    }

    private static JToken ToLowerCase(JToken model)
    {
        if (model is JProperty obj)
            return new JProperty(obj.Name.ToLowerInvariant(), ToLowerCase(obj.Value));
        if (model is JArray arr)
        {
            var copy = new JArray();
            foreach (var item in arr)
            {
                copy.Add(ToLowerCase(item));
            }
            return copy;
        }
        if (model is JObject)
        {
            var copy = new JObject();
            foreach (var prop in model.Children<JProperty>())
            {
                var newProp = (JProperty)ToLowerCase(prop);
                if (copy.Property(newProp.Name) is { } existing)
                {
                    if (existing.Value is JObject exJobj)
                        exJobj.Merge(newProp.Value);
                }
                else
                    copy.Add(newProp);
            }
            return copy;
        }
        return model.DeepClone();
    }
}
