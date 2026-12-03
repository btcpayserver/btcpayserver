using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Form;
using BTCPayServer.Forms;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Primitives;
using Newtonsoft.Json.Linq;
using Xunit;

namespace BTCPayServer.Tests;

[Collection(nameof(NonParallelizableCollectionDefinition))]
[Trait("Integration", "Integration")]
public class FormTests : UnitTestBase
{
    public FormTests(ITestOutputHelper helper) : base(helper)
    {
    }

    [Fact]
    [Trait("FastTest", "FastTest")]
    public void FormProvidersRejectOversizedValuesAndForgedFieldsetValues()
    {
        var oversized = new string('x', 10_001);
        var input = new Field { Name = "reference", Type = "text", Value = oversized };
        var textarea = new Field { Name = "notes", Type = "textarea", Value = oversized };

        new HtmlInputFormProvider().Validate(new Form(), input);
        new HtmlTextareaFormProvider().Validate(new Form(), textarea);

        Assert.NotEmpty(input.ValidationErrors);
        Assert.NotEmpty(textarea.ValidationErrors);

        var fieldset = new Field
        {
            Name = "server",
            Type = "fieldset",
            Value = "forged"
        };
        new HtmlFieldsetFormProvider().Validate(new Form(), fieldset);
        Assert.Null(fieldset.Value);
    }

    [Fact]
    [Trait("FastTest", "FastTest")]
    public void ConstantFieldsAreSerializedAndInvalidAdjustmentsAreRejected()
    {
        var providers = new FormComponentProviders(
        [
            new HtmlInputFormProvider(),
            new HtmlTextareaFormProvider(),
            new HtmlFieldsetFormProvider()
        ]);
        var service = new FormDataService(null!, providers);
        var form = new Form
        {
            Fields =
            [
                new Field
                {
                    Name = "server",
                    Type = "fieldset",
                    Constant = true,
                    Fields = [new Field { Name = "secret", Type = "hidden", Value = "server-only" }]
                }
            ]
        };

        Assert.Equal("server-only", service.GetValues(form)["server"]["secret"]);
        Assert.Equal("server-only", service.GenerateInvoiceParametersFromForm(form).Metadata["server"]["secret"]);

        form = new Form
        {
            Fields =
            [
                new Field
                {
                    Name = $"{FormDataService.InvoiceParameterPrefix}amount_adjustment",
                    Type = "hidden",
                    Value = "not-a-number"
                }
            ]
        };
        var modelState = new ModelStateDictionary();
        Assert.False(service.Validate(form, modelState));
        Assert.False(modelState.IsValid);
    }


    [Theory]
    [InlineData("invoice_amount", "3 ", null)]
    [InlineData("invoice_amount", null, "invoice_amount_adjustment")]
    [InlineData("invoice_amount_adjustment", "3 ", "invoice_amount")]
    [InlineData("invoice_amount_multiply_adjustment", "3 ", "invoice_amount")]
    [InlineData("invoice_amount_adjustment", null, null)]
    [InlineData("invoice_amount_multiply_adjustment", null, null)]
    [Trait("FastTest", "FastTest")]
    public void UnresolvedMappedPricesCannotGenerateInvoices(string priceField, string value, string extraField)
    {
        var (service, form) = CreateMappedPriceForm(priceField, value, extraField);

        // These inputs remain valid for information-only forms, but cannot determine an invoice price.
        Assert.True(service.Validate(form, new ModelStateDictionary()));
        Assert.Throws<FormatException>(() => service.GenerateInvoiceParametersFromForm(form));
    }

    [Theory]
    [InlineData("invoice_amount", "3", null, 2)]
    [InlineData("invoice_amount", "0", null, 0)]
    [InlineData("invoice_amount_adjustment", "3", null, 2)]
    [InlineData("invoice_amount_adjustment", "3", "invoice_amount", 3)]
    [InlineData("invoice_amount_multiply_adjustment", "3", "invoice_amount", 2)]
    [InlineData("invoice_amount_adjustment", null, "invoice_amount", 1)]
    [InlineData("invoice_amount_multiply_adjustment", null, "invoice_amount", 1)]
    [Trait("FastTest", "FastTest")]
    public void ResolvedPricesAndEmptyOptionalAdjustmentsCanGenerateInvoices(string priceField, string value,
        string extraField, decimal expected)
    {
        var (service, form) = CreateMappedPriceForm(priceField, value, extraField);

        Assert.Equal(expected, service.GenerateInvoiceParametersFromForm(form).Amount);
    }

    [Fact]
    [Trait("FastTest", "FastTest")]
    public void IntentionalTopUpFormsCanStillGenerateInvoices()
    {
        var (service, form) = CreateMappedPriceForm("invoice_amount", null, null);
        form.Fields[1].AdditionalData.Clear();

        Assert.Null(service.GenerateInvoiceParametersFromForm(form).Amount);
        Assert.Null(service.GenerateInvoiceParametersFromForm(new Form()).Amount);
    }

    private static (FormDataService Service, Form Form) CreateMappedPriceForm(string priceField, string value,
        string extraField)
    {
        var service = new FormDataService(null!, new FormComponentProviders(
        [
            new HtmlInputFormProvider(),
            new FieldValueMirror()
        ]));
        var form = new Form
        {
            Fields =
            [
                new Field { Name = "quantity", Type = "number", Value = value },
                new Field
                {
                    Name = priceField, Type = "mirror", Value = "quantity",
                    AdditionalData = new Dictionary<string, JToken>
                    {
                        ["valuemap"] = new JObject { ["0"] = "0", ["3"] = "2" }
                    }
                }
            ]
        };
        if (extraField is not null)
            form.Fields.Add(new Field { Name = extraField, Type = "hidden", Constant = true, Value = "1" });
        return (service, form);
    }

    [Fact(Timeout = TestUtils.TestTimeout)]
    [Trait("Integration", "Integration")]  
    public async Task CanParseForm()
    {
        using var tester = CreateServerTester();
        await tester.StartAsync();
        var user = tester.NewAccount();
        user.GrantAccess();
        var service = tester.PayTester.GetService<FormDataService>();

        var form = new Form()
        {
            Fields = new List<Field>
            {
                Field.Create("Enter your email", "item1", 1.ToString(), true, null, "email"),
                Field.Create("Name", "item2", 2.ToString(), true, null),
                Field.Create("Name", "invoice_test", 2.ToString(), true, null),
                new Field
                {
                    Name = "invoice",
                    Type = "fieldset",
                    Fields = new List<Field>
                    {
                        Field.Create("Name", "test", 3.ToString(), true, null),
                        Field.Create("Name", "item4", 4.ToString(), true, null),
                        Field.Create("Name", "item5", 5.ToString(), true, null),
                    }
                }
            }
        };
        Assert.False(service.IsFormSchemaValid(form.ToString(), out _, out _));
        form = new Form
        {
            Fields = new List<Field>
            {
                Field.Create("Enter your email", "item1", 1.ToString(), true, null, "email"),
                Field.Create("Name", "item2", 2.ToString(), true, null),
                Field.Create("Name", "invoice_item3", 2.ToString(), true, null),
                new Field
                {
                    Name = "invoice",
                    Type = "fieldset",
                    Fields = new List<Field> {Field.Create("Name", "test", 3.ToString(), true, null),}
                }
            }
        };


        Assert.True(service.IsFormSchemaValid(form.ToString(), out _, out _));
        form.ApplyValuesFromForm(new FormCollection(new Dictionary<string, StringValues>()
        {
            {"item1", new StringValues("updated")},
            {"item2", new StringValues("updated")},
            {"invoice_item3", new StringValues("updated")},
            {"invoice_test", new StringValues("updated")}
        }));
        foreach (var f in form.GetAllFields())
        {
            if (f.Field.Type == "fieldset")
                continue;
            Assert.Equal("updated", f.Field.Value);
        }

        form = new Form()
        {
            Fields = new List<Field>
            {
                Field.Create("Enter your email", "item1", 1.ToString(), true, null, "email"),
                Field.Create("Name", "item2", 2.ToString(), true, null),
                Field.Create("Name", "invoice_item3", 2.ToString(), true, null),
                new Field
                {
                    Name = "invoice",
                    Type = "fieldset",
                    Fields = new List<Field>
                    {
                        new() {Name = "test", Type = "text", Constant = true, Value = "original"}
                    }
                }
            }
        };
        form.ApplyValuesFromForm(new FormCollection(new Dictionary<string, StringValues>()
        {
            {"item1", new StringValues("updated")},
            {"item2", new StringValues("updated")},
            {"invoice_item3", new StringValues("updated")},
            {"invoice_test", new StringValues("updated")}
        }));

        foreach (var f in form.GetAllFields())
        {
            var field = f.Field;
            if (field.Type == "fieldset")
                continue;
            switch (f.FullName)
            {
                case "invoice_test":
                    Assert.Equal("original", field.Value);
                    break;
                default:
                    Assert.Equal("updated", field.Value);
                    break;
            }
        }

        form = new Form()
        {
            Fields = new List<Field>
            {
                Field.Create("Enter your email", "item1", 1.ToString(), true, null, "email"),
                Field.Create("Name", "item2", 2.ToString(), true, null),
                Field.Create("Name", "invoice_item3", 2.ToString(), true, null),
                new Field
                {
                    Name = "invoice",
                    Type = "fieldset",
                    Constant = true,
                    Fields = new List<Field>
                    {
                        new() {Name = "test", Type = "text", Value = "original"}
                    }
                }
            }
        };
        form.ApplyValuesFromForm(new FormCollection(new Dictionary<string, StringValues>()
        {
            {"item1", new StringValues("updated")},
            {"item2", new StringValues("updated")},
            {"invoice_item3", new StringValues("updated")},
            {"invoice_test", new StringValues("updated")}
        }));

        foreach (var f in form.GetAllFields())
        {
            var field = f.Field;
            if (field.Type == "fieldset")
                continue;
            switch (f.FullName)
            {
                case "invoice_test":
                    Assert.Equal("original", field.Value);
                    break;
                default:
                    Assert.Equal("updated", field.Value);
                    break;
            }
        }

        var obj = service.GetValues(form);
        Assert.Equal("original", obj["invoice"]["test"].Value<string>());
        Assert.Equal("updated", obj["invoice_item3"].Value<string>());
        Assert.Equal("original",
            service.GenerateInvoiceParametersFromForm(form).Metadata["invoice"]["test"].Value<string>());
        Clear(form);
        service.SetValues(form, obj);
        obj = service.GetValues(form);
        Assert.Equal("original", obj["invoice"]["test"].Value<string>());
        Assert.Equal("updated", obj["invoice_item3"].Value<string>());

        form = new Form()
        {
            Fields = new List<Field>(){
                new Field
                {
                    Type = "fieldset",
                    Fields = new List<Field>
                    {
                        new() {Name = "test", Type = "text"}
                    }
                }
            }
        };
        
        service.SetValues(form, obj);
        obj = service.GetValues(form);
        Assert.Null(obj["test"].Value<string>());
        
        service.SetValues(form, new JObject { ["test"] = "hello" });
        obj = service.GetValues(form);
        Assert.Equal("hello", obj["test"].Value<string>());

        var req = service.GenerateInvoiceParametersFromForm(form);
        Assert.Null(req.Amount);
        Assert.Null(req.Currency);
        
        form.Fields.Add(new Field
        {
            Name = $"{FormDataService.InvoiceParameterPrefix}amount",
            Type = "number",
            Value = "1"
        });
        req = service.GenerateInvoiceParametersFromForm(form);
        Assert.Equal(1, req.Amount);
        
        form.Fields.Add(new Field
        {
            Name = $"{FormDataService.InvoiceParameterPrefix}amount_adjustment",
            Type = "number",
            Value = "1"
        });
        req = service.GenerateInvoiceParametersFromForm(form);
        Assert.Equal(2, req.Amount);
        form.Fields.Add(new Field
        {
            Name = $"{FormDataService.InvoiceParameterPrefix}amount_adjustment2",
            Type = "number",
            Value = "2"
        });
        form.Fields.Add(new Field
        {
            Name = $"{FormDataService.InvoiceParameterPrefix}currency",
            Type = "text",
            Value = "eur"
        });
        req = service.GenerateInvoiceParametersFromForm(form);
        Assert.Equal("eur", req.Currency);
        Assert.Equal(4, req.Amount);
        

        form.Fields.Add(new Field
        {
            Name = $"{FormDataService.InvoiceParameterPrefix}amount_multiply_adjustment",
            Type = "number",
            Value = "2"
        });
        
        req = service.GenerateInvoiceParametersFromForm(form);
        Assert.Equal(8, req.Amount);
        
        
        form.Fields.Add(new Field
        {
            Name = $"{FormDataService.InvoiceParameterPrefix}amount_multiply_adjustment1",
            Type = "number",
            Value = "2"
        });
        
        req = service.GenerateInvoiceParametersFromForm(form);
        Assert.Equal(16, req.Amount);
    }

    private void Clear(Form form)
    {
        foreach (var f in form.Fields.Where(f => !f.Constant))
            f.Value = null;
    }
}
