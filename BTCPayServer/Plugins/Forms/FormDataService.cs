#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Form;
using BTCPayServer.Client.Models;
using BTCPayServer.Data;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json.Linq;

namespace BTCPayServer.Forms;

public class FormDataService
{
    public const string InvoiceParameterPrefix = "invoice_";
    private readonly ApplicationDbContextFactory _applicationDbContextFactory;
    private readonly FormComponentProviders _formProviders;

    public FormDataService(
        ApplicationDbContextFactory applicationDbContextFactory,
        FormComponentProviders formProviders)
    {
        _applicationDbContextFactory = applicationDbContextFactory;
        _formProviders = formProviders;
    }

    public static readonly Form StaticFormEmail = new()
    {
        Fields = new List<Field> { Field.Create("Enter your email", "buyerEmail", null, true, null, "email") }
    };

    public static readonly Form StaticFormAddress = new()
    {
        Fields = new List<Field>
        {
            Field.Create("Enter your email", "buyerEmail", null, true, null, "email"),
            Field.Create("Name", "buyerName", null, true, null),
            Field.Create("Address Line 1", "buyerAddress1", null, true, null),
            Field.Create("Address Line 2", "buyerAddress2", null, false, null),
            Field.Create("City", "buyerCity", null, true, null),
            Field.Create("Postcode", "buyerZip", null, true, null),
            Field.Create("State", "buyerState", null, false, null),
            new SelectField
            {
                Name = "buyerCountry",
                Label = "Country",
                Required = true,
                Type = "select",
                Options = "Afghanistan, Albania, Algeria, Andorra, Angola, Antigua and Barbuda, Argentina, Armenia, Australia, Austria, Azerbaijan, The Bahamas, Bahrain, Bangladesh, Barbados, Belarus, Belgium, Belize, Benin, Bhutan, Bolivia, Bosnia and Herzegovina, Botswana, Brazil, Brunei, Bulgaria, Burkina Faso, Burundi, Cabo Verde, Cambodia, Cameroon, Canada, Central African Republic (CAR), Chad, Chile, China, Colombia, Comoros, Democratic Republic of the Congo, Republic of the Congo, Costa Rica, Cote d'Ivoire, Croatia, Cuba, Cyprus, Czech Republic, Denmark, Djibouti, Dominica, Dominican Republic, Ecuador, Egypt, El Salvador, Equatorial Guinea, Eritrea, Estonia, Eswatini (formerly Swaziland), Ethiopia, Fiji, Finland, France, Gabon, The Gambia, Georgia, Germany, Ghana, Greece, Grenada, Guatemala, Guinea, Guinea-Bissau, Guyana, Haiti, Honduras, Hungary, Iceland, India, Indonesia, Iran, Iraq, Ireland, Israel, Italy, Jamaica, Japan, Jordan, Kazakhstan, Kenya, Kiribati, Kosovo, Kuwait, Kyrgyzstan, Laos, Latvia, Lebanon, Lesotho, Liberia, Libya, Liechtenstein, Lithuania, Luxembourg, Madagascar, Malawi, Malaysia, Maldives, Mali, Malta, Marshall Islands, Mauritania, Mauritius, Mexico, Micronesia, Moldova, Monaco, Mongolia, Montenegro, Morocco, Mozambique, Myanmar (formerly Burma), Namibia, Nauru, Nepal, Netherlands, New Zealand, Nicaragua, Niger, Nigeria, North Korea, North Macedonia (formerly Macedonia), Norway, Oman, Pakistan, Palau, Palestine, Panama, Papua New Guinea, Paraguay, Peru, Philippines, Poland, Portugal, Qatar, Romania, Russia, Rwanda, Saint Kitts and Nevis, Saint Lucia, Saint Vincent and the Grenadines, Samoa, San Marino, Sao Tome and Principe, Saudi Arabia, Senegal, Serbia, Seychelles, Sierra Leone, Singapore, Slovakia, Slovenia, Solomon Islands, Somalia, South Africa, South Korea, South Sudan, Spain, Sri Lanka, Sudan, Suriname, Sweden, Switzerland, Syria, Taiwan, Tajikistan, Tanzania, Thailand, Timor-Leste (formerly East Timor), Togo, Tonga, Trinidad and Tobago, Tunisia, Turkey, Turkmenistan, Tuvalu, Uganda, Ukraine, United Arab Emirates (UAE), United Kingdom (UK), United States of America (USA), Uruguay, Uzbekistan, Vanuatu, Vatican City (Holy See), Venezuela, Vietnam, Yemen, Zambia, Zimbabwe.".Split(',').Select(s => new SelectListItem(s,s)).ToList()

            }
        }
    };

    private static readonly Dictionary<string, (string selectText, string name, Form form)> _hardcodedOptions = new()
    {
        {"", ("Do not request any information", null, null)!},
        {"Email", ("Request email address only", "Provide your email address", StaticFormEmail )},
        {"Address", ("Request shipping address", "Provide your address", StaticFormAddress)},
    };

    public async Task<SelectList> GetSelect(string storeId, string selectedFormId)
    {
        var forms = await GetForms(storeId);
        return new SelectList(_hardcodedOptions.Select(pair => new SelectListItem(pair.Value.selectText, pair.Key, selectedFormId == pair.Key)).Concat(forms.Select(data => new SelectListItem(data.Name, data.Id, data.Id == selectedFormId))),
            nameof(SelectListItem.Value), nameof(SelectListItem.Text));
    }

    public async Task<List<FormData>> GetForms(string storeId)
    {
        ArgumentNullException.ThrowIfNull(storeId);
        await using var context = _applicationDbContextFactory.CreateContext();
        return await context.Forms.Where(data => data.StoreId == storeId).ToListAsync();
    }

    public async Task<FormData?> GetForm(string storeId, string? id)
    {
        if (id is null)
        {
            return null;
        }
        await using var context = _applicationDbContextFactory.CreateContext();
        return await context.Forms.Where(data => data.Id == id && data.StoreId == storeId).FirstOrDefaultAsync();
    }
    // A form attached to a payment request or an app is either hardcoded (those have no store) or owned by that object's store.
    public Task<FormData?> GetCheckoutForm(string storeId, string? id)
    {
        return id is not null && _hardcodedOptions.ContainsKey(id) ? GetForm(id) : GetForm(storeId, id);
    }
    public async Task<FormData?> GetForm(string? id)
    {
        if (id is null)
        {
            return null;
        }

        if (_hardcodedOptions.TryGetValue(id, out var hardcodedForm))
        {
            return new FormData
            {
                Config = hardcodedForm.form.ToString(),
                Id = id,
                Name = hardcodedForm.name,
                Public = false
            };
        }
        await using var context = _applicationDbContextFactory.CreateContext();
        return await context.Forms.Where(data => data.Id == id).FirstOrDefaultAsync();
    }

    public async Task RemoveForm(string id, string storeId)
    {
        await using var context = _applicationDbContextFactory.CreateContext();
        var item = await context.Forms.SingleOrDefaultAsync(data => data.StoreId == storeId && id == data.Id);
        if (item is not null)
            context.Remove(item);
        await context.SaveChangesAsync();
    }

    public async Task AddOrUpdateForm(FormData data)
    {
        await using var context = _applicationDbContextFactory.CreateContext();

        context.Update(data);
        await context.SaveChangesAsync();
    }

    public bool Validate(Form form, ModelStateDictionary modelState)
    {
        var context = new FormComponentContext(form);
        _formProviders.Validate(context, modelState);
        var amountFields = $"{InvoiceParameterPrefix}amount";
        var addAdjustment = $"{InvoiceParameterPrefix}amount_adjustment";
        var multiplyAdjustment = $"{InvoiceParameterPrefix}amount_multiply_adjustment";
        foreach (var field in form.GetAllFields())
        {
            if (field.FullName != amountFields &&
                !field.FullName.StartsWith(addAdjustment) &&
                !field.FullName.StartsWith(multiplyAdjustment))
                continue;
            var value = GetValue(context, field.Field);
            if (!string.IsNullOrEmpty(value) &&
                !decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
                modelState.AddModelError(field.Field.Name, "Invalid numeric value");
        }
        return modelState.IsValid;
    }

    public bool IsFormSchemaValid(string schema, [MaybeNullWhen(false)] out Form form, [MaybeNullWhen(false)] out string error)
    {
        error = null;
        form = null;
        try
        {
            form = Form.Parse(schema);
            if (!form.ValidateFieldNames(out var errors))
            {
                error = errors.First();
            }
        }
        catch (Exception ex)
        {
            error = $"Form config was invalid: {ex.Message}";
        }
        return error is null && form is not null;
    }

    public CreateInvoiceRequest GenerateInvoiceParametersFromForm(Form form)
    {
        var context = new FormComponentContext(form);
        var fieldsByFullName = context.FieldsByFullName;
        var hasMappedPrice = false;
        string? GetPriceValue(Field? field, bool optional = false)
        {
            var value = GetValue(context, field);
            if (field?.Type == "mirror" &&
                field.AdditionalData?.TryGetValue("valuemap", out var valueMap) is true && valueMap is JObject)
            {
                hasMappedPrice = true;
                if (string.IsNullOrEmpty(value) &&
                    (!optional || !string.IsNullOrEmpty(field.Value is null ? null : fieldsByFullName.GetValueOrDefault(field.Value)?.Value)))
                    throw new FormatException("No price matches this value");
            }
            return value;
        }

        var amtRaw = GetPriceValue(fieldsByFullName.GetValueOrDefault($"{InvoiceParameterPrefix}amount"));
        var amt = string.IsNullOrEmpty(amtRaw) ? (decimal?) null : decimal.Parse(amtRaw, CultureInfo.InvariantCulture);
        foreach (var f in form.GetAllFields())
        {
            if (f.FullName.StartsWith($"{InvoiceParameterPrefix}amount_adjustment"))
            {
                var adjustmentRaw = GetPriceValue(f.Field, optional: true);
                if (!string.IsNullOrEmpty(adjustmentRaw))
                {
                    var adjustment = decimal.Parse(adjustmentRaw, CultureInfo.InvariantCulture);
                    if (amt is null)
                    {
                        amt = adjustment;
                    }
                    else
                    {
                        amt += adjustment;
                    }
                }
            }
            if (f.FullName.StartsWith($"{InvoiceParameterPrefix}amount_multiply_adjustment"))
            {
                var adjustmentRaw = GetPriceValue(f.Field, optional: true);
                if (!string.IsNullOrEmpty(adjustmentRaw))
                {
                    var adjustmentM = decimal.Parse(adjustmentRaw, CultureInfo.InvariantCulture);
                    if (amt is not null)
                    {
                        amt *= adjustmentM;
                    }
                }
            }
        }
        
        // An unresolved mapped price must not become a customer-chosen amount.
        if (hasMappedPrice && amt is null)
            throw new FormatException("The form price could not be calculated");

        if(amt is not null)
        {
            amt = Math.Max(0, amt.Value);
        }
        return new CreateInvoiceRequest
        {
            Currency = GetValue(context, fieldsByFullName.GetValueOrDefault($"{InvoiceParameterPrefix}currency")),
            Amount = amt,
            Metadata = GetValues(context),
        };
    }

    public string? GetValue(Form form, string field)
    {
        var context = new FormComponentContext(form);
        return GetValue(context, context.FieldsByFullName.GetValueOrDefault(field));
    }

    public string? GetValue(Form form, Field? field)
        => field is null ? null : GetValue(new FormComponentContext(form), field);

    public JObject GetValues(Form form)
        => GetValues(new FormComponentContext(form));

    private string? GetValue(FormComponentContext context, Field? field)
    {
        if (field is null)
            return null;
        return _formProviders.TypeToComponentProvider.TryGetValue(field.Type, out var provider)
            ? provider.GetValue(context, field)
            : field.Value;
    }

    private JObject GetValues(FormComponentContext context)
    {
        var r = new JObject();

        foreach (var f in context.Form.GetAllFields())
        {
            var node = r;
            for (int i = 0; i < f.Path.Count - 1; i++)
            {
                var p = f.Path[i];
                var child = node[p] as JObject;
                if (child is null)
                {
                    child = new JObject();
                    node[p] = child;
                }
                node = child;
            }

            node[f.Field.Name] = GetValue(context, f.Field);
        }
        return r;
    }
    
    public void SetValues(Form form, JObject values)
    {
        SetValues(new FormComponentContext(form), string.Empty, values);
    }

    private void SetValues(FormComponentContext context, string prefix, JObject values)
    {
        foreach (var prop in values.Properties())
        {
            var separator = prefix.Length > 0 && prop.Name.Length > 0 ? "_" : string.Empty;
            if (prefix.Length + separator.Length + prop.Name.Length > Form.MaxFullNameLength)
                continue;
            var fullName = prefix + separator + prop.Name;
            if (prop.Value.Type == JTokenType.Object)
            {
                SetValues(context, fullName, (JObject)prop.Value);
            }
            else if (prop.Value.Type == JTokenType.String)
            {
                if (context.FieldsByFullName.TryGetValue(fullName, out var f) && !f.Constant)
                {
                    if (_formProviders.TypeToComponentProvider.TryGetValue(f.Type, out var formComponentProvider))
                    {
                        formComponentProvider.SetValue(context, f, prop.Value);
                    }
                }
            }
        }
    }
}
