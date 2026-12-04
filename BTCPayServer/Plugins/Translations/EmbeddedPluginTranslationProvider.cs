using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace BTCPayServer.Plugins.Translations;

public class EmbeddedPluginTranslationProvider(Assembly assembly) : IPluginTranslationProvider
{
    private readonly Lazy<Dictionary<string, IReadOnlyDictionary<string, string>>> _byCode = new(() => Load(assembly));

    public Task<IReadOnlyDictionary<string, string>?> GetTranslations(string languageCode)
    {
        _byCode.Value.TryGetValue(languageCode, out var translations);
        return Task.FromResult(translations);
    }

    static Dictionary<string, IReadOnlyDictionary<string, string>> Load(Assembly assembly)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        const string folder = ".Translations.";
        foreach (var name in assembly.GetManifestResourceNames())
        {
            var i = name.LastIndexOf(folder, StringComparison.OrdinalIgnoreCase);
            if (i < 0 || !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                continue;

            var code = name[(i + folder.Length)..^".json".Length];
            if (code.Equals("en", StringComparison.OrdinalIgnoreCase))
                continue; 

            using var stream = assembly.GetManifestResourceStream(name);
            if (stream is null)
                continue;

            using var reader = new StreamReader(stream);
            var json = JObject.Parse(reader.ReadToEnd());
            result[code] = json.Properties()
                .Where(p => !p.Name.StartsWith('_') && p.Value.Type == JTokenType.String && !string.IsNullOrWhiteSpace(p.Value.ToString()))
                .ToDictionary(p => p.Name.Trim(), p => p.Value.ToString());
        }
        return result;
    }
}
