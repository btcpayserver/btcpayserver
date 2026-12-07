using System;
using System.ComponentModel.DataAnnotations;
using BTCPayServer.Abstractions.Form;
using Newtonsoft.Json.Linq;

namespace BTCPayServer.Forms;

public interface IFormComponentProvider
{
    string View { get; }
    void Validate(FormComponentContext context, Field field);
    void Register(FormComponentRegistrationContext context);
    string GetValue(FormComponentContext context, Field field);
    void SetValue(FormComponentContext context, Field field, JToken value);
}

public abstract class FormComponentProviderBase : IFormComponentProvider
{
    protected const int MaxValueLength = 10_000;

    public abstract string View { get; }
    public abstract void Register(FormComponentRegistrationContext context);
    public virtual string GetValue(FormComponentContext context, Field field)
    {
        return field.Value;
    }

    [Obsolete("Use GetValue(FormComponentContext, Field) instead.")]
    public virtual string GetValue(Form form, Field field) => GetValue(new FormComponentContext(form), field);

    public void SetValue(FormComponentContext context, Field field, JToken value)
    {
        field.Value = value.ToString();
    }

    public abstract void Validate(FormComponentContext context, Field field);

    public void ValidateField<T>(Field field) where T : ValidationAttribute, new()
    {
        var result = new T().GetValidationResult(field.Value, new ValidationContext(field) { DisplayName = field.Label, MemberName = field.Name });
        if (result != null)
            field.ValidationErrors.Add(result.ErrorMessage);
    }
}
