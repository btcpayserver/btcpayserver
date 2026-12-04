using System.Collections.Generic;
using System.Linq;
using BTCPayServer.Abstractions.Form;

namespace BTCPayServer.Forms;

// Create a new context for each processing pass so field additions and renames are reflected.
public class FormComponentContext
{
    public FormComponentContext(Form form)
    {
        Form = form;
        FieldsByFullName = form.GetAllFields().ToDictionary(f => f.FullName, f => f.Field);
    }

    public Form Form { get; }
    public IReadOnlyDictionary<string, Field> FieldsByFullName { get; }
}

public class FormComponentRegistrationContext
{
    public FormComponentRegistrationContext(Dictionary<string, IFormComponentProvider> typeToComponentProvider)
    {
        TypeToComponentProvider = typeToComponentProvider;
    }

    public Dictionary<string, IFormComponentProvider> TypeToComponentProvider { get; }
}
