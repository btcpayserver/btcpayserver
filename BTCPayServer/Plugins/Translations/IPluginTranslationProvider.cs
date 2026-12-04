using System.Collections.Generic;
using System.Threading.Tasks;

namespace BTCPayServer.Plugins.Translations;

public interface IPluginTranslationProvider
{
    Task<IReadOnlyDictionary<string, string>?> GetTranslations(string languageCode);
}
