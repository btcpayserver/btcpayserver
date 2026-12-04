using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using BTCPayServer.Abstractions.Form;
using Microsoft.AspNetCore.Mvc.Rendering;
using Newtonsoft.Json.Linq;

namespace BTCPayServer.Forms;

public class HtmlSelectFormProvider : FormComponentProviderBase
{
    public override void Register(FormComponentRegistrationContext context)
    {
        context.TypeToComponentProvider.Add("select", this);
    }

    public override string View => "Forms/SelectElement";

    public override void Validate(FormComponentContext context, Field field)
    {
        if (field.Required)
        {
            ValidateField<RequiredAttribute>(field);
        }

        if (field.ValidationErrors.Count != 0)
            return;

        var value = field.Value ?? string.Empty;
        var selectField = SelectField.FromField(field);
        if (selectField?.Options != null &&
            (selectField.Options.Count != 0 || value.Length != 0) &&
            !selectField.Options.Any(o => !o.Disabled && string.Equals(o.Value, value, System.StringComparison.Ordinal)))
        {
            field.ValidationErrors.Add($"{field.Label} contains an invalid option");
        }
    }
}

public class SelectField : Field
{
    public List<SelectListItem> Options { get; set; }

    public static SelectField FromField(Field field)
    {
        if (field is SelectField selectField)
            return selectField;
        selectField = JObject.FromObject(field).ToObject<SelectField>();
        // asp-items rescans the options for each group reference. Deserialized groups never share a reference.
        selectField?.Options?.ForEach(item =>
        {
            item.Disabled |= item.Group?.Disabled is true;
            item.Group = null;
        });
        return selectField;
    }
}
