using BTCPayServer.Abstractions.Form;
using Newtonsoft.Json.Linq;

namespace BTCPayServer.Forms;

public class HtmlFieldsetFormProvider : IFormComponentProvider
{
    public string View => "Forms/FieldSetElement";

    public void Register(FormComponentRegistrationContext context)
    {
        context.TypeToComponentProvider.Add("fieldset", this);
    }

    public string GetValue(FormComponentContext context, Field field)
    {
        return null;
    }

    public void SetValue(FormComponentContext context, Field field, JToken value)
    {
        //ignored
    }

    public void Validate(FormComponentContext context, Field field)
    {
        field.Value = null;
    }
}
