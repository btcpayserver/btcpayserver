using System.Globalization;
using System.IO;
using System.Text.Json;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;

namespace BTCPayServer.Services;

internal class StrictJsonHelper(IOptions<MvcNewtonsoftJsonOptions> options) : IJsonHelper
{
    private readonly Newtonsoft.Json.JsonSerializer _serializer = CreateSerializer(options.Value.SerializerSettings);
    private readonly JsonDocumentOptions _documentOptions = new() { MaxDepth = options.Value.SerializerSettings.MaxDepth ?? 64 };
    private readonly JsonSerializerOptions _outputOptions = new() { MaxDepth = options.Value.SerializerSettings.MaxDepth ?? 64 };

    private static Newtonsoft.Json.JsonSerializer CreateSerializer(JsonSerializerSettings settings)
    {
        var serializer = Newtonsoft.Json.JsonSerializer.Create(settings);
        serializer.StringEscapeHandling = StringEscapeHandling.EscapeHtml;
        return serializer;
    }

    public IHtmlContent Serialize(object value)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        using (var jsonWriter = new JsonTextWriter(writer))
            _serializer.Serialize(jsonWriter, value);

        using var document = JsonDocument.Parse(writer.ToString(), _documentOptions);
        return new HtmlString(System.Text.Json.JsonSerializer.Serialize(document.RootElement, _outputOptions));
    }
}
