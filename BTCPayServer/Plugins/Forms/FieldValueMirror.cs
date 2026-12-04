using System.Collections.Generic;
using BTCPayServer.Abstractions.Form;
using Newtonsoft.Json.Linq;

namespace BTCPayServer.Forms;

public class FieldValueMirror : IFormComponentProvider
{
    public string View { get; } = null;
    public void Validate(FormComponentContext context, Field field)
    {
        if (field.Value is null || !context.FieldsByFullName.ContainsKey(field.Value))
        {
            field.ValidationErrors = new List<string> {$"{field.Name} requires {field.Value} to be present"};
        }
    }

    public void Register(FormComponentRegistrationContext context)
    {
        context.TypeToComponentProvider.Add("mirror", this);
    }

    public string GetValue(FormComponentContext context, Field field)
    {
        var rawValue = field.Value is null ? null : context.FieldsByFullName.GetValueOrDefault(field.Value)?.Value;
        if (string.IsNullOrEmpty(rawValue))
            return null;

        if (field.AdditionalData?.TryGetValue("valuemap", out var valueMap) is true &&
            valueMap is JObject map)
        {
            return map.TryGetValue(rawValue, out var mappedValue)
                ? mappedValue.Value<string>()
                : null;
        }

        return rawValue;
    }

    public void SetValue(FormComponentContext context, Field field, JToken value)
    {
        //ignored
    }
}
