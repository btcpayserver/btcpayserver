using System;
using System.ComponentModel.DataAnnotations;

namespace BTCPayServer.Plugins.Translations.Views;

public class EditTranslationViewModel : TranslationMetadataViewModel
{
    [Display(Name = "Translations")]
    public string Translations { get; set; }
    [Display(Name = "Overrides")]
    public string Overrides { get; set; } = "{}";
    public int Lines { get; set; }
    public string Command { get; set; }
    public bool CanEditMetadata { get; set; }
    public string ContributionUrl { get; set; }

    internal EditTranslationViewModel SetTranslations(LocalizerService.LoadedTranslations translations)
    {
        Translations = translations.Originals.ToJsonFormat();
        Overrides = translations.Overrides.ToJsonFormat();
        Lines = Math.Clamp(translations.Originals.Records.Count, 10, 30);
        return this;
    }
}
