#nullable enable
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Data;
using BTCPayServer.Services;
using Dapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Newtonsoft.Json.Linq;

namespace BTCPayServer.Plugins.Translations
{
    public class InMemoryDefaultTranslationProvider(KeyValuePair<string, string?>[] values) : IDefaultTranslationProvider
    {
        public Task<KeyValuePair<string, string?>[]> GetDefaultTranslations()
        {
            return Task.FromResult(values);
        }
    }
    public class LocalizerService(
        ILogger<LocalizerService> logger,
        ApplicationDbContextFactory contextFactory,
        ISettingsAccessor<PoliciesSettings> settingsAccessor,
        IEnumerable<IDefaultTranslationProvider> defaultTranslationProviders,
        IEnumerable<IPluginTranslationProvider> pluginTranslationProviders,
        IMemoryCache memoryCache)
    {
        public record LoadedTranslations(Translations Translations, Translations Originals, Translations Overrides, string LangName, LanguageMetadata LanguageMetadata);
        LoadedTranslations _LoadedTranslations = new(Translations.Default, Translations.Default, new Translations([]), Translations.DefaultLanguage, new("en", false));
        readonly object _loadLock = new();
        long _loadGeneration;

        static readonly TimeSpan CacheIdle = TimeSpan.FromMinutes(30);
        static readonly MemoryCacheEntryOptions UserChoiceOptions = new() { SlidingExpiration = CacheIdle };
        static string GetTranslationsCacheKey(string name) => $"{nameof(LocalizerService)}-translations-{name}";
        static string GetUserChoiceCacheKey(string userId) => $"{nameof(LocalizerService)}-user-{userId}";

        CancellationTokenSource _translationsChanged = new();
        public LoadedTranslations ServerTranslations => _LoadedTranslations;
        public Translations Translations => _LoadedTranslations.Translations;
        public string ServerLanguage => _LoadedTranslations.LangName;

        public void SetUserLanguage(string userId, string? translationName) => memoryCache.Set(GetUserChoiceCacheKey(userId), translationName, UserChoiceOptions);

        /// <summary>
        /// Load the translation of the server into memory
        /// </summary>
        /// <returns></returns>
        public async Task Load()
        {
            long generation;
            lock (_loadLock)
                generation = ++_loadGeneration;
            try
            {
                var translations = await GetTranslations(settingsAccessor.Settings.LangTranslation);
                lock (_loadLock)
                {
                    // A newer reload may already have published updated metadata.
                    if (generation == _loadGeneration)
                        _LoadedTranslations = translations;
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to load translations");
                throw;
            }
        }

        public static bool IsInstalledTranslation(string translationName, IEnumerable<Translation> installed)
        {
            return installed.Any(t => t.TranslationName == translationName);
        }

        public async Task<LoadedTranslations?> GetUserTranslations(string? translationName)
        {
            if (string.IsNullOrEmpty(translationName) || translationName == _LoadedTranslations.LangName)
                return null;

            var key = GetTranslationsCacheKey(translationName);
            var loading = memoryCache.GetOrCreate(key, async entry =>
            {
                entry.SlidingExpiration = CacheIdle;
                entry.AddExpirationToken(new CancellationChangeToken(_translationsChanged.Token));
                return await GetTranslation(translationName) is null ? null : await GetTranslations(translationName);
            })!;
            try
            {
                return await loading;
            }
            catch
            {
                if (memoryCache.TryGetValue(key, out Task<LoadedTranslations?>? current) && ReferenceEquals(current, loading))
                    memoryCache.Remove(key);
                throw;
            }
        }

        public async Task<LoadedTranslations?> GetTranslationsForUser(ClaimsPrincipal principal, UserManager<ApplicationUser> userManager)
        {
            var userId = userManager.GetUserId(principal);
            if (userId is null)
                return null;
            var key = GetUserChoiceCacheKey(userId);
            if (!memoryCache.TryGetValue(key, out string? choice))
            {
                var stored = (await userManager.FindByIdAsync(userId))?.GetBlob()?.LangTranslation;
                choice = memoryCache.GetOrCreate(key, e => { e.SlidingExpiration = CacheIdle; return stored; });
            }
            return await GetUserTranslations(choice);
        }
        void InvalidateUserTranslations() => Interlocked.Exchange(ref _translationsChanged, new CancellationTokenSource()).Cancel();

        async Task RefreshTranslations()
        {
            InvalidateUserTranslations();
            await Load();
        }

        public static LanguageMetadata ResolveMetadata(string? translationName, Translation[] dictionaries)
        {
            var metadata = dictionaries.FirstOrDefault(t => t.TranslationName == translationName)?.LanguageMetadata;
            return new LanguageMetadata(string.IsNullOrWhiteSpace(metadata?.Code) ? "en" : metadata.Code.Trim(), metadata?.Rtl ?? false);
        }

        public async Task<LoadedTranslations> GetTranslations(string? translationName)
        {
            await using var ctx = contextFactory.CreateContext();
            return await GetTranslations(translationName, ctx.Database.GetDbConnection());
        }

        async Task<LoadedTranslations> GetTranslations(string? translationName, DbConnection conn, DbTransaction? transaction = null)
        {
            translationName = string.IsNullOrEmpty(translationName) ? Translations.DefaultLanguage : translationName;
            var metadata = ResolveMetadata(translationName, await GetTranslations(conn, transaction));
            var defaults = await GetDefaultTranslations();
            var pluginLayer = await GetPluginTranslations(metadata.Code, defaults);
            var originals = new Translations(
                await conn.QueryAsync<KeyValuePair<string, string?>>(
                    "SELECT sentence AS key, translation AS value FROM lang_translations WHERE dict_id=@translationName",
                    new { translationName }, transaction), pluginLayer);
            var overrides = new Translations(
                await conn.QueryAsync<KeyValuePair<string, string?>>(
                    "SELECT sentence AS key, translation AS value FROM lang_translation_overrides WHERE dict_id=@translationName",
                    new { translationName }, transaction));
            return new LoadedTranslations(overrides.WithFallback(originals), originals, overrides, translationName, metadata);
        }


        async Task<Translations> GetDefaultTranslations()
        {
            var defaultDict = Translations.Default;
            var loading = defaultTranslationProviders.Select(d => d.GetDefaultTranslations()).ToArray();
            Dictionary<string, string?> additionalDefault = new();
            foreach (var defaultProvider in loading)
            {
                foreach (var kv in await defaultProvider)
                {
                    additionalDefault.TryAdd(kv.Key, string.IsNullOrEmpty(kv.Value) ? kv.Key : kv.Value);
                }
            }
            return new Translations(additionalDefault, defaultDict);
        }

        async Task<Translations> GetPluginTranslations(string? code, Translations defaults)
        {
            code = code?.Trim();
            if (string.IsNullOrWhiteSpace(code) || code.Equals("en", StringComparison.OrdinalIgnoreCase))
                return defaults;

            var codes = new List<string> { code };
            var dash = code.IndexOf('-');
            if (dash > 0)
                codes.Add(code[..dash]); // "fr-FR" -> "fr"

            var merged = new Dictionary<string, string?>();
            foreach (var c in codes)
            {
                foreach (var provider in pluginTranslationProviders)
                {
                    IReadOnlyDictionary<string, string>? translations;
                    try
                    {
                        translations = await provider.GetTranslations(c);
                    }
                    catch (Exception e)
                    {
                        logger.LogWarning(e, "Plugin translation provider {Provider} failed for {Code}", provider.GetType().Name, c);
                        continue;
                    }
                    if (translations is null)
                        continue;

                    foreach (var kv in translations)
                    {
                        if (string.IsNullOrWhiteSpace(kv.Key) || string.IsNullOrWhiteSpace(kv.Value))
                            continue;
                        merged.TryAdd(kv.Key, kv.Value);
                    }
                }
            }
            return merged.Count == 0 ? defaults : new Translations(merged, defaults);
        }

        public async Task Save(Translation translation, Translations translations, LanguageMetadata? metadata = null)
        {
            await using (var ctx = contextFactory.CreateContext())
            {
                var conn = ctx.Database.GetDbConnection();
                await conn.OpenAsync();
                await using var transaction = await conn.BeginTransactionAsync();
                var source = await conn.QuerySingleAsync<string>(
                    "SELECT source FROM lang_dictionaries WHERE dict_id=@name FOR UPDATE",
                    new { name = translation.TranslationName }, transaction);
                if (source is not ("Custom" or "File"))
                    throw new InvalidOperationException("Only custom and file-loaded dictionaries can replace original translations.");
                await SaveTranslations(conn, transaction, translation.TranslationName, translations, metadata);
                if (metadata is not null)
                    await UpdateCustomMetadata(conn, transaction, translation.TranslationName, metadata);
                await transaction.CommitAsync();
            }
            await RefreshTranslations();
        }

        public async Task SaveOverrides(Translation translation, Translations overrides, Translations? originals = null, LanguageMetadata? metadata = null)
        {
            await using (var ctx = contextFactory.CreateContext())
            {
                var conn = ctx.Database.GetDbConnection();
                await conn.OpenAsync();
                await using var transaction = await conn.BeginTransactionAsync();
                var source = await conn.QuerySingleAsync<string>(
                    "SELECT source FROM lang_dictionaries WHERE dict_id=@name FOR UPDATE",
                    new { name = translation.TranslationName }, transaction);
                if ((originals is not null || metadata is not null) && source != "Custom")
                    throw new InvalidOperationException("Only custom dictionaries have editable original translations and metadata.");
                if (originals is not null)
                    await SaveTranslations(conn, transaction, translation.TranslationName, originals, metadata);
                if (metadata is not null)
                    await UpdateCustomMetadata(conn, transaction, translation.TranslationName, metadata);
                var loaded = await GetTranslations(translation.TranslationName, conn, transaction);
                await ReplaceTranslations(conn, transaction, translation.TranslationName, overrides, loaded.Originals, true);
                await transaction.CommitAsync();
            }
            await RefreshTranslations();
        }

        // Returns true for a new installation, false for an update.
        public async Task<bool> SaveLanguagePack(string translationName, Translations translations, string version, LanguageMetadata metadata)
        {
            bool created;
            await using (var ctx = contextFactory.CreateContext())
            {
                var conn = ctx.Database.GetDbConnection();
                await conn.OpenAsync();
                await using var transaction = await conn.BeginTransactionAsync();
                created = await conn.ExecuteAsync(
                    "INSERT INTO lang_dictionaries (dict_id, source) VALUES (@translationName, 'LanguagePack') ON CONFLICT (dict_id) DO NOTHING",
                    new { translationName }, transaction) != 0;
                if (await UpdateMetadata(conn, transaction, translationName, version, metadata) == 0)
                    throw new InvalidOperationException($"Translation '{translationName}' is not a downloaded language pack.");
                await SaveTranslations(conn, transaction, translationName, translations, metadata);
                await transaction.CommitAsync();
            }
            await RefreshTranslations();
            return created;
        }

        async Task SaveTranslations(DbConnection conn, DbTransaction transaction, string translationName, Translations translations, LanguageMetadata? metadata = null)
        {
            metadata ??= ResolveMetadata(translationName, await GetTranslations(conn, transaction));
            var fallback = await GetPluginTranslations(metadata.Code, await GetDefaultTranslations());
            await ReplaceTranslations(conn, transaction, translationName, translations, fallback, false);
        }

        static async Task ReplaceTranslations(DbConnection conn, DbTransaction transaction, string translationName, Translations translations, Translations originals, bool overrides)
        {
            // Keep defaults dynamic and store only meaningful local differences.
            var entries = translations.Where(t => t.Value != originals[t.Key]).ToArray();
            var table = overrides ? "lang_translation_overrides" : "lang_translations";
            await conn.ExecuteAsync($"DELETE FROM {table} WHERE dict_id=@translationName", new { translationName }, transaction);
            await conn.ExecuteAsync(
                $"INSERT INTO {table} (dict_id, sentence, translation) SELECT @translationName, sentence, translation FROM unnest(@keys, @values) AS t(sentence, translation)",
                new { translationName, keys = entries.Select(t => t.Key).ToArray(), values = entries.Select(t => t.Value).ToArray() }, transaction);
        }

        public record Translation(string TranslationName, string Source, JObject Metadata, bool HasOverrides = false)
        {
            private JObject _metadata = Metadata;
            public LanguageMetadata LanguageMetadata { get; private init; } = Metadata.ToObject<LanguageMetadata>() ?? new();
            public JObject Metadata
            {
                get => _metadata;
                init
                {
                    _metadata = value;
                    LanguageMetadata = value.ToObject<LanguageMetadata>() ?? new();
                }
            }
        }
        /// <summary>
        /// The installed translations as dropdown items, sorted by name. Used by the server-wide language
        /// setting, and shared here so a per-user language setting can list the same languages.
        /// </summary>
        public async Task<List<SelectListItem>> GetTranslationsSelectList()
        {
            return ToSelectListItems(await GetTranslations());
        }

        public static List<SelectListItem> ToSelectListItems(IEnumerable<Translation> translations)
        {
            return translations.Select(t => new SelectListItem(t.TranslationName, t.TranslationName)).OrderBy(t => t.Value).ToList();
        }

        public async Task<Translation[]> GetTranslations()
        {
            await using var ctx = contextFactory.CreateContext();
            return await GetTranslations(ctx.Database.GetDbConnection());
        }

        static async Task<Translation[]> GetTranslations(DbConnection conn, DbTransaction? transaction = null)
        {
            var rows = await conn.QueryAsync<(string dict_id, string? source, string? metadata, bool has_overrides)>(
                """
                SELECT dict_id, source, metadata, EXISTS(SELECT 1 FROM lang_translation_overrides o WHERE o.dict_id=d.dict_id)
                FROM lang_dictionaries d
                """, transaction: transaction);
            return rows.Select(r => new Translation(r.dict_id, r.source ?? "", JsonParser.ParseObject(r.metadata ?? "{}"), r.has_overrides)).ToArray();
        }
        public async Task<Translation?> GetTranslation(string name)
        {
            await using var ctx = contextFactory.CreateContext();
            var db = ctx.Database.GetDbConnection();
            return (await GetTranslations(db)).FirstOrDefault(t => t.TranslationName == name);
        }

        public async Task<Translation> CreateTranslation(string langName, string source, LanguageMetadata? metadata = null)
        {
            metadata ??= new();
            var json = JObject.FromObject(metadata);
            await using var ctx = contextFactory.CreateContext();
            var db = ctx.Database.GetDbConnection();
            await db.ExecuteAsync("INSERT INTO lang_dictionaries (dict_id, source, metadata) VALUES (@langName, @source, @metadata::jsonb)",
                new { langName, source, metadata = json.ToString() });
            await RefreshTranslations();
            return new Translation(langName, source ?? "", json);
        }

        public async Task DeleteTranslation(string translationName)
        {
            await using var ctx = contextFactory.CreateContext();
            var db = ctx.Database.GetDbConnection();
            await db.ExecuteAsync("DELETE FROM lang_dictionaries WHERE dict_id=@dict_id AND source IN ('Custom', 'LanguagePack')", new { dict_id = translationName });
            await RefreshTranslations();
        }

        public async Task UpdateMetadata(string translationName, string version, LanguageMetadata metadata)
        {
            await using var ctx = contextFactory.CreateContext();
            await UpdateMetadata(ctx.Database.GetDbConnection(), null, translationName, version, metadata);
            await RefreshTranslations();
        }

        static Task<int> UpdateMetadata(DbConnection conn, DbTransaction? transaction, string translationName, string version, LanguageMetadata metadata) =>
            conn.ExecuteAsync(
                "UPDATE lang_dictionaries SET metadata = COALESCE(metadata, '{}'::jsonb) || jsonb_build_object('version', @version::text, 'rtl', @rtl::boolean, 'code', @code::text) WHERE dict_id = @dict_id AND source='LanguagePack'",
                new
                {
                    dict_id = translationName,
                    version,
                    rtl = metadata.Rtl,
                    code = string.IsNullOrWhiteSpace(metadata.Code) ? null : metadata.Code.Trim()
                }, transaction);

        static Task<int> UpdateCustomMetadata(DbConnection conn, DbTransaction? transaction, string translationName, LanguageMetadata metadata) =>
            conn.ExecuteAsync(
                "UPDATE lang_dictionaries SET metadata = COALESCE(metadata, '{}'::jsonb) || @metadata::jsonb WHERE dict_id=@translationName AND source='Custom'",
                new { translationName, metadata = JObject.FromObject(metadata).ToString() }, transaction);
    }
}
