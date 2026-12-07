using System;
using System.ComponentModel.DataAnnotations;
using BTCPayServer.Abstractions.Form;
using BTCPayServer.Validation;

namespace BTCPayServer.Forms;

public class HtmlInputFormProvider : FormComponentProviderBase
{
    public override void Register(FormComponentRegistrationContext context)
    {
        foreach (var t in new[] {
            "text",
            "checkbox",
            "password",
            "hidden",
            "color",
            "date",
            "datetime-local",
            "month",
            "week",
            "time",
            "email",
            "number",
            "url",
            "tel"})
            context.TypeToComponentProvider.Add(t, this);
    }
    public override string View => "Forms/InputElement";

    public override void Validate(FormComponentContext context, Field field)
    {
        // Dispatch through the legacy overload so existing plugin overrides still run.
#pragma warning disable CS0618
        Validate(context.Form, field);
#pragma warning restore CS0618
    }

    [Obsolete("Override Validate(FormComponentContext, Field) instead.")]
    public virtual void Validate(Form form, Field field)
    {
        if (field.Required)
        {
            ValidateField<RequiredAttribute>(field);
            if (field.ValidationErrors.Count != 0)
                return;
        }
        else if (string.IsNullOrEmpty(field.Value))
            return;

        if (field.Value.Length > MaxValueLength)
            field.ValidationErrors.Add($"The value must be at most {MaxValueLength} characters.");
        if (field.Type == "email")
            ValidateField<MailboxAddressAttribute>(field);
    }
}
