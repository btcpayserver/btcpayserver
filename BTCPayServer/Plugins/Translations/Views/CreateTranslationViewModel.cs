using System.ComponentModel.DataAnnotations;

namespace BTCPayServer.Plugins.Translations.Views;
public class CreateTranslationViewModel : TranslationMetadataViewModel
{
    [Required(AllowEmptyStrings = false)]
    public string Name { get; set; }
}
