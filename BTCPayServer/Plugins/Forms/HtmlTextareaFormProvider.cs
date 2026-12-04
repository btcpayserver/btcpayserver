using System.ComponentModel.DataAnnotations;
using BTCPayServer.Abstractions.Form;

namespace BTCPayServer.Forms;

public class HtmlTextareaFormProvider : FormComponentProviderBase
{
    public override void Register(FormComponentRegistrationContext context)
    {
        context.TypeToComponentProvider.Add("textarea", this);
    }

    public override string View => "Forms/TextareaElement";

    public override void Validate(FormComponentContext context, Field field)
    {
        if (field.Required)
            ValidateField<RequiredAttribute>(field);
        if (field.Value?.Length > MaxValueLength)
            field.ValidationErrors.Add($"The value must be at most {MaxValueLength} characters.");
    }
}
