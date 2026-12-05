using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BTCPayServer.Plugins.Translations;
using BTCPayServer.Services;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace BTCPayServer.Tests;

public partial class LanguageServiceTests
{
    [Fact(Timeout = TestTimeout)]
    [Trait("Integration", "Integration")]
    public async Task OverridesSurviveSourceUpdatesAndResetToLatestOriginals()
    {
        using var tester = CreateServerTester(newDb: true);
        await tester.StartAsync();
        var localizer = tester.PayTester.GetService<LocalizerService>();
        await localizer.SaveLanguagePack("Japanese", Translations.CreateFromJson("""{"Password":"Published"}"""), "one", new("ja"));
        var dictionary = await localizer.GetTranslation("Japanese");
        var cached = await localizer.GetUserTranslations("Japanese");
        Assert.Equal("Published", cached!.Translations["Password"]);

        await localizer.SaveOverrides(dictionary!, Translations.CreateFromJson("""{"Password":"Local","Additional":"Extra"}"""));
        var corrected = await localizer.GetUserTranslations("Japanese");
        Assert.NotSame(cached, corrected);
        Assert.Equal("Local", corrected!.Translations["Password"]);
        Assert.Equal("Published", corrected.Originals["Password"]);
        Assert.Equal("Extra", corrected.Translations["Additional"]);
        Assert.True((await localizer.GetTranslation("Japanese"))!.HasOverrides);

        tester.PayTester.GetService<ISettingsAccessor<PoliciesSettings>>().Settings.LangTranslation = "Japanese";
        await localizer.Load();
        await localizer.SaveLanguagePack("Japanese", Translations.CreateFromJson("""{"Password":"Local"}"""), "two", new("ja"));
        Assert.Equal("Local", localizer.ServerTranslations.Overrides["Password"]);
        await localizer.SaveLanguagePack("Japanese", Translations.CreateFromJson("""{"Password":"Updated"}"""), "three", new("ja"));
        Assert.Equal("Local", localizer.Translations["Password"]);
        Assert.Equal("Updated", localizer.ServerTranslations.Originals["Password"]);

        // Blank and null values reset corrections, rather than translating to the source key.
        await localizer.SaveOverrides(dictionary!, Translations.CreateFromJson(
            """{"Password":"","Additional":null}""", useSourceForEmptyValues: false));
        Assert.Equal("Updated", localizer.Translations["Password"]);
        Assert.Null(localizer.Translations["Additional"]);
        Assert.Empty(localizer.ServerTranslations.Overrides);
        await localizer.SaveOverrides(dictionary!, Translations.CreateFromJson("""{"Password":"Updated"}"""));
        Assert.Empty(localizer.ServerTranslations.Overrides);
        Assert.False((await localizer.GetTranslation("Japanese"))!.HasOverrides);

        await localizer.SaveOverrides(dictionary!, Translations.CreateFromJson("""{"Password":"Temporary"}"""));
        await localizer.SaveOverrides(dictionary!, new Translations([]));
        Assert.Equal("Updated", localizer.Translations["Password"]);
    }

    [Fact(Timeout = TestTimeout)]
    [Trait("Integration", "Integration")]
    public async Task EnglishAndFileOverridesRemainSeparateFromTheirSources()
    {
        using var tester = CreateServerTester(newDb: true);
        await tester.StartAsync();
        var localizer = tester.PayTester.GetService<LocalizerService>();
        var english = await localizer.GetTranslation("English");
        await localizer.SaveOverrides(english!, Translations.CreateFromJson("""{"Password":"English local correction"}"""));
        Assert.Equal("English local correction", localizer.Translations["Password"]);
        await localizer.CreateTranslation("Independent", "Custom");
        Assert.Equal(Translations.Default["Password"], (await localizer.GetTranslations("Independent")).Translations["Password"]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => localizer.SaveOverrides(
            english!, new Translations([]), Translations.CreateFromJson("""{"Password":"Forged original"}""")));
        Assert.Equal("English local correction", localizer.Translations["Password"]);

        var file = await localizer.CreateTranslation("FromFile", "File");
        await localizer.Save(file, Translations.CreateFromJson("""{"Password":"File original"}"""));
        await localizer.SaveOverrides(file, Translations.CreateFromJson("""{"Password":"File correction"}"""));
        await localizer.Save(file, Translations.CreateFromJson("""{"Password":"Updated file"}"""));
        var loaded = await localizer.GetTranslations("FromFile");
        Assert.Equal("Updated file", loaded.Originals["Password"]);
        Assert.Equal("File correction", loaded.Translations["Password"]);
    }


    [Fact(Timeout = TestTimeout)]
    [Trait("Integration", "Integration")]
    public async Task SavingOriginalsKeepsPluginDefaultsDynamic()
    {
        using var tester = CreateServerTester(newDb: true);
        await tester.StartAsync();
        var defaults = new[] { KeyValuePair.Create("Plugin sentence", "Plugin original") };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var localizer = new LocalizerService(
            tester.PayTester.GetService<ILogger<LocalizerService>>(),
            tester.PayTester.GetService<BTCPayServer.Data.ApplicationDbContextFactory>(),
            tester.PayTester.GetService<ISettingsAccessor<PoliciesSettings>>(),
            [new InMemoryDefaultTranslationProvider(defaults)], [], cache);
        var dictionary = await localizer.CreateTranslation("Custom", "Custom");
        var originals = (await localizer.GetTranslations("Custom")).Originals;
        Assert.Equal("Plugin original", originals["Plugin sentence"]);
        await localizer.Save(dictionary, originals);
        defaults[0] = KeyValuePair.Create("Plugin sentence", "Updated plugin");
        Assert.Equal("Updated plugin", (await localizer.GetTranslations("Custom")).Originals["Plugin sentence"]);
        await localizer.SaveOverrides(dictionary, Translations.CreateFromJson("""{"Plugin sentence":"Local plugin correction"}"""));
        defaults[0] = KeyValuePair.Create("Plugin sentence", "Another plugin update");
        var corrected = await localizer.GetTranslations("Custom");
        Assert.Equal("Another plugin update", corrected.Originals["Plugin sentence"]);
        Assert.Equal("Local plugin correction", corrected.Translations["Plugin sentence"]);
    }

    class FakePluginTranslations(Dictionary<string, Dictionary<string, string>> byCode) : IPluginTranslationProvider
    {
        public Dictionary<string, Dictionary<string, string>> ByCode { get; } = byCode;

        public Task<IReadOnlyDictionary<string, string>?> GetTranslations(string languageCode) =>
            Task.FromResult<IReadOnlyDictionary<string, string>?>(
                ByCode.TryGetValue(languageCode, out var v) ? new Dictionary<string, string>(v) : null);
    }

    [Fact(Timeout = TestTimeout)]
    [Trait("Integration", "Integration")]
    public async Task PluginTranslationsSitBetweenDictionaryAndEnglish()
    {
        using var tester = CreateServerTester(newDb: true);
        await tester.StartAsync();
        var defaults = new[]
        {
            KeyValuePair.Create<string, string?>("Buy ticket", "Buy ticket"),
            KeyValuePair.Create<string, string?>("Save ticket", "Save ticket"),
            KeyValuePair.Create<string, string?>("Only in fr", "Only in fr"),
            KeyValuePair.Create<string, string?>("Not translated", "Not translated")
        };
        var plugin = new FakePluginTranslations(new()
        {
            ["fr-FR"] = new() { ["Buy ticket"] = "Acheter un billet", ["Save ticket"] = "Plugin wording" },
            ["fr"] = new() { ["Only in fr"] = "Seulement fr", ["Buy ticket"] = "Should lose to fr-FR" }
        });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var localizer = new LocalizerService(
            tester.PayTester.GetService<ILogger<LocalizerService>>(),
            tester.PayTester.GetService<BTCPayServer.Data.ApplicationDbContextFactory>(),
            tester.PayTester.GetService<ISettingsAccessor<PoliciesSettings>>(),
            [new InMemoryDefaultTranslationProvider(defaults)], [plugin], cache);

        var dictionary = await localizer.CreateTranslation("French", "Custom", new LanguageMetadata("fr-FR", false));
        await localizer.Save(dictionary, Translations.CreateFromJson("""{"Save ticket":"Enregistrer le billet"}"""));

        var t = (await localizer.GetTranslations("French")).Translations;
        Assert.Equal("Acheter un billet", t["Buy ticket"]);
        Assert.Equal("Seulement fr", t["Only in fr"]);
        Assert.Equal("Enregistrer le billet", t["Save ticket"]);
        Assert.Equal("Not translated", t["Not translated"]);

        // Saving the editor's originals must not copy the plugin's translations into the dictionary
        await localizer.Save(dictionary, (await localizer.GetTranslations("French")).Originals);
        plugin.ByCode["fr-FR"]["Buy ticket"] = "Acheter une place"; // the plugin ships an improved translation
        Assert.Equal("Acheter une place", (await localizer.GetTranslations("French")).Translations["Buy ticket"]);
        Assert.Equal("Enregistrer le billet", (await localizer.GetTranslations("French")).Translations["Save ticket"]);

        // Overrides win over everything, including plugin translations
        await localizer.SaveOverrides(dictionary, Translations.CreateFromJson("""{"Buy ticket":"Réserver"}"""));
        Assert.Equal("Réserver", (await localizer.GetTranslations("French")).Translations["Buy ticket"]);

        // English dictionaries ignore plugin translations
        await localizer.CreateTranslation("EnglishCopy", "Custom", new LanguageMetadata("en", false));
        Assert.Equal("Buy ticket", (await localizer.GetTranslations("EnglishCopy")).Translations["Buy ticket"]);
    }

    class ThrowingPluginTranslations : IPluginTranslationProvider
    {
        public Task<IReadOnlyDictionary<string, string>?> GetTranslations(string languageCode) =>
            throw new InvalidOperationException("Broken plugin");
    }

    [Fact(Timeout = TestTimeout)]
    [Trait("Integration", "Integration")]
    public async Task BrokenPluginTranslationProviderDoesNotBreakTranslations()
    {
        using var tester = CreateServerTester(newDb: true);
        await tester.StartAsync();
        var defaults = new[] { KeyValuePair.Create<string, string?>("Buy ticket", "Buy ticket") };
        var working = new FakePluginTranslations(new() { ["fr-FR"] = new() { ["Buy ticket"] = "Acheter un billet" } });
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var localizer = new LocalizerService(
            tester.PayTester.GetService<ILogger<LocalizerService>>(),
            tester.PayTester.GetService<BTCPayServer.Data.ApplicationDbContextFactory>(),
            tester.PayTester.GetService<ISettingsAccessor<PoliciesSettings>>(),
            [new InMemoryDefaultTranslationProvider(defaults)], [new ThrowingPluginTranslations(), working], cache);

        await localizer.CreateTranslation("French", "Custom", new LanguageMetadata("fr-FR", false));
        Assert.Equal("Acheter un billet", (await localizer.GetTranslations("French")).Translations["Buy ticket"]);
    }


    [Fact(Timeout = TestTimeout)]
    [Trait("Playwright", "Playwright")]
    public async Task CustomTranslationTabsSaveAtomically()
    {
        await using var tester = CreatePlaywrightTester(newDb: true);
        await tester.StartAsync();
        await tester.RegisterNewUser(true);
        await tester.CreateNewStore();
        var localizer = tester.Server.PayTester.GetService<LocalizerService>();
        await localizer.CreateTranslation("Custom", "Custom");
        await tester.Page.GotoAsync(new Uri(tester.ServerUri, "server/translations/Custom").ToString());
        var originals = tester.Page.Locator(".translation-editor__translations");
        var overrides = tester.Page.Locator(".translation-editor__overrides");
        await originals.FillAsync("""{"Password":"New original"}""");
        await tester.Page.Locator(".translation-metadata__code").FillAsync("ja");
        await tester.Page.Locator(".translation-editor__overrides-tab").ClickAsync();
        await overrides.FillAsync("{invalid");
        await tester.ClickPagePrimary();
        await Expect(overrides).ToBeVisibleAsync();
        await Expect(overrides).ToHaveValueAsync("{invalid");
        var unchanged = await localizer.GetTranslations("Custom");
        Assert.Equal(Translations.Default["Password"], unchanged.Originals["Password"]);
        Assert.Equal("en", unchanged.LanguageMetadata.Code);

        await overrides.FillAsync("""{"Password":"New original","Additional":"Extra"}""");
        await tester.Page.Locator(".translation-editor__translations-tab").ClickAsync();
        await Expect(originals).ToHaveValueAsync("""{"Password":"New original"}""");
        await tester.ClickPagePrimary();
        var saved = await localizer.GetTranslations("Custom");
        Assert.Equal("New original", saved.Originals["Password"]);
        Assert.Equal("ja", saved.LanguageMetadata.Code);
        Assert.Null(saved.Overrides["Password"]); // Compare to the originals saved in the same transaction.
        Assert.Equal("Extra", saved.Overrides["Additional"]);
    }

    [Fact(Timeout = TestTimeout)]
    [Trait("Integration", "Integration")]
    public async Task CanMigrateFallbacksToIndependentSnapshots()
    {
        var tester = CreateDBTester();
        await tester.MigrateUntil("20261129120000_TranslationOverrides");
        await using var ctx = tester.CreateContext();
        var db = ctx.Database.GetDbConnection();
        await db.ExecuteAsync("""
            INSERT INTO lang_dictionaries (dict_id, fallback, source, metadata) VALUES
                ('Parent', 'English', 'LanguagePack', '{"code":"ja","rtl":true,"version":"keep"}'),
                ('VariantA', 'Parent', 'Custom', '{"code":" ","rtl":false}'),
                ('VariantB', 'VariantA', 'Custom', '{}'),
                ('OtherVariant', 'Parent', 'Custom', '{}'),
                ('CycleA', NULL, 'Custom', '{}'),
                ('CycleB', 'CycleA', 'Custom', '{}');
            UPDATE lang_dictionaries SET fallback='CycleB' WHERE dict_id='CycleA';
            INSERT INTO lang_translations (dict_id, sentence, translation) VALUES
                ('English', 'Password', 'English correction'),
                ('Parent', 'Password', 'Parent wording'),
                ('Parent', 'Inherited', 'Inherited wording'),
                ('VariantA', 'Password', 'A wording'),
                ('OtherVariant', 'Password', 'Other wording'),
                ('CycleA', 'Cycle key', 'Cycle wording');
            """);
        await tester.CompleteMigrations();

        var a = (await db.QueryAsync<(string sentence, string translation)>(
            "SELECT sentence, translation FROM lang_translations WHERE dict_id='VariantB'")).ToDictionary(t => t.sentence, t => t.translation);
        Assert.Equal("A wording", a["Password"]);
        Assert.Equal("Inherited wording", a["Inherited"]);
        Assert.Equal("Other wording", await db.QuerySingleAsync<string>(
            "SELECT translation FROM lang_translations WHERE dict_id='OtherVariant' AND sentence='Password'"));
        Assert.Equal(2, await db.QuerySingleAsync<int>(
            "SELECT count(*) FROM lang_translations WHERE dict_id IN ('CycleA','CycleB') AND sentence='Cycle key'"));
        var metadata = JsonParser.ParseObject(await db.QuerySingleAsync<string>(
            "SELECT metadata FROM lang_dictionaries WHERE dict_id='VariantB'"));
        Assert.Equal("ja", metadata["code"]!.Value<string>());
        Assert.False(metadata["rtl"]!.Value<bool>());
        Assert.Equal("keep", await db.QuerySingleAsync<string>("SELECT metadata->>'version' FROM lang_dictionaries WHERE dict_id='Parent'"));
        Assert.Equal("English correction", await db.QuerySingleAsync<string>(
            "SELECT translation FROM lang_translation_overrides WHERE dict_id='English' AND sentence='Password'"));
        Assert.Equal(0, await db.QuerySingleAsync<int>("SELECT count(*) FROM lang_translations WHERE dict_id='English'"));
        Assert.Equal(2, a.Count); // Do not freeze built-in defaults into snapshots.

        await db.ExecuteAsync("UPDATE lang_translations SET translation='New parent wording' WHERE dict_id='Parent' AND sentence='Password'");
        Assert.Equal("A wording", await db.QuerySingleAsync<string>(
            "SELECT translation FROM lang_translations WHERE dict_id='VariantB' AND sentence='Password'"));
        await db.ExecuteAsync("DELETE FROM lang_dictionaries WHERE dict_id='Parent'");
        Assert.Equal("A wording", await db.QuerySingleAsync<string>(
            "SELECT translation FROM lang_translations WHERE dict_id='VariantB' AND sentence='Password'"));
    }
}
