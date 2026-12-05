using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Models;
using BTCPayServer.Plugins.Translations;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BTCPayServer.Tests;

public class EmbeddedPluginTranslationProviderTests
{
    [Fact(Timeout = TestUtils.TestTimeout)]
    [Trait("Fast", "Fast")]
    public async Task PluginCanRegisterTranslationsFromEmbeddedResources()
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
            .Split(Path.PathSeparator)
            .Concat(new[]
            {
                typeof(BaseBTCPayServerPlugin).Assembly.Location,
                typeof(Extensions).Assembly.Location,
                typeof(IServiceCollection).Assembly.Location
            })
            .Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            $"TranslationPlugin.{Guid.NewGuid():N}",
            [CSharpSyntaxTree.ParseText("""
                using BTCPayServer;
                using BTCPayServer.Abstractions.Models;
                using Microsoft.Extensions.DependencyInjection;

                public class TranslationPlugin : BaseBTCPayServerPlugin
                {
                    public override void Execute(IServiceCollection services)
                    {
                        services.AddPluginTranslations(typeof(TranslationPlugin).Assembly);
                    }
                }
                """)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var resources = new Dictionary<string, string>
        {
            ["TranslationPlugin.Translations.fr.json"] = """
                {
                  "Buy ticket": "Acheter un billet",
                  " Padded key ": "Texte",
                  "_comment": "Not a translation",
                  "Empty": "",
                  "Blank": " ",
                  "Null": null,
                  "Number": 42,
                  "Object": {}
                }
                """,
            ["TranslationPlugin.Translations.fr-FR.json"] = """{"Buy ticket":"Réserver"}""",
            ["TranslationPlugin.Translations.en.json"] = """{"Buy ticket":"Not an English default"}""",
            ["TranslationPlugin.Translations.es.txt"] = "Not JSON",
            ["TranslationPlugin.Other.de.json"] = "Not JSON"
        };
        using var assemblyStream = new MemoryStream();
        var result = compilation.Emit(assemblyStream, manifestResources: resources.Select(resource =>
            new ResourceDescription(resource.Key, () => new MemoryStream(Encoding.UTF8.GetBytes(resource.Value)), isPublic: true)));
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));

        var assembly = Assembly.Load(assemblyStream.ToArray());
        var plugin = (BaseBTCPayServerPlugin)Activator.CreateInstance(assembly.GetType("TranslationPlugin")!);
        var services = new ServiceCollection();
        plugin.Execute(services);
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredService<IPluginTranslationProvider>();

        var french = await provider.GetTranslations("FR");
        Assert.NotNull(french);
        Assert.Equal(2, french.Count);
        Assert.Equal("Acheter un billet", french["Buy ticket"]);
        Assert.Equal("Texte", french["Padded key"]);
        var regional = await provider.GetTranslations("fr-fr");
        Assert.NotNull(regional);
        Assert.Equal("Réserver", Assert.Single(regional).Value);
        Assert.Null(await provider.GetTranslations("en"));
        Assert.Null(await provider.GetTranslations("es"));
        Assert.Null(await provider.GetTranslations("de"));
        Assert.Null(await provider.GetTranslations("ja"));
    }
}
