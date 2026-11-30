#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BTCPayServer.Plugins.Translations
{
    public class LanguagePackUpdateService(IHttpClientFactory httpClientFactory, IMemoryCache memoryCache)
    {
        public record LanguageManifestEntry(
            string Name,
            string? Native,
            string? MaintainerHandle,
            string? MaintainerUrl,
            DateTimeOffset? Updated,
            string File,
            string Sha,
            LanguageMetadata LanguageMetadata)
        {
            internal static LanguageManifestEntry FromDto(ManifestLanguageDto dto)
            {
                var (handle, url) = SplitMaintainer(dto.Maintainer);
                DateTimeOffset? updated = null;
                if (DateTimeOffset.TryParse(dto.Updated, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out var parsed))
                    updated = parsed;
                return new LanguageManifestEntry(
                    dto.Name ?? string.Empty,
                    dto.Native,
                    handle,
                    url,
                    updated,
                    dto.File ?? string.Empty,
                    dto.Sha ?? string.Empty,
                    new LanguageMetadata(dto.Code, dto.Rtl ?? false));
            }

            private static (string? Handle, string? Url) SplitMaintainer(string? raw)
            {
                if (string.IsNullOrEmpty(raw)) return (null, null);
                var split = raw.Split('|', 2);
                return (split[0], split.Length > 1 ? split[1] : null);
            }
        }

        public sealed record DownloadedLanguagePack
        {
            public required string TranslationsJson { get; init; }
            public required LanguageManifestEntry Manifest { get; init; }
        }

        internal record ManifestLanguageDto(
            string? Name,
            string? Native,
            string? Maintainer,
            string? Updated,
            string? File,
            string? Sha,
            bool? Rtl,
            string? Code);

        internal record ManifestRootDto(ManifestLanguageDto[]? Languages, string? Redirect);
        private sealed record ManifestSnapshot(LanguageManifestEntry[] Entries, Uri ManifestUri);

        private const string ManifestCacheKey = "translations.manifest";
        public const string HttpClientName = "BTCPayServer.Plugins.Translations";
        private static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(1);

        private async Task<ManifestSnapshot> GetSnapshot(CancellationToken cancellationToken = default)
        {
            if (memoryCache.TryGetValue(ManifestCacheKey, out ManifestSnapshot? cached) && cached is not null)
                return cached;

            var manifestUri = new Uri("https://raw.githubusercontent.com/btcpayserver/btcpayserver-translator/main/manifest.json");
            var root = ParseManifest(await GetTrusted(manifestUri, cancellationToken));
            if (!string.IsNullOrEmpty(root.Redirect))
            {
                if (!Uri.TryCreate(root.Redirect, UriKind.Absolute, out manifestUri))
                    throw new InvalidOperationException($"Manifest redirect '{root.Redirect}' is not an absolute URI.");

                root = ParseManifest(await GetTrusted(manifestUri, cancellationToken));
            }
            var entries = root.Languages!.Select(LanguageManifestEntry.FromDto)
                .Where(e => !string.IsNullOrEmpty(e.Name)).ToArray();
            var snapshot = new ManifestSnapshot(entries, manifestUri);
            memoryCache.Set(ManifestCacheKey, snapshot, CacheLifetime);
            return snapshot;
        }

        private static ManifestRootDto ParseManifest(byte[] body)
        {
            using var stream = new MemoryStream(body);
            using var reader = new StreamReader(stream);
            return JsonConvert.DeserializeObject<ManifestRootDto>(reader.ReadToEnd()) is { Languages: not null } root
                ? root : throw new InvalidOperationException("Manifest is missing the 'Languages' array.");
        }

        private static bool IsTrusted(Uri uri) =>
            uri.Scheme == Uri.UriSchemeHttps
            && string.Equals(uri.Host, "raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
            && uri.AbsolutePath.StartsWith("/btcpayserver/", StringComparison.OrdinalIgnoreCase);

        private async Task<byte[]> GetTrusted(Uri uri, CancellationToken cancellationToken = default)
        {
            if (!IsTrusted(uri))
                throw new InvalidOperationException($"'{uri}' is outside the trusted repository.");

            using var client = httpClientFactory.CreateClient(HttpClientName);
            client.Timeout = TimeSpan.FromSeconds(30);
            using var response = await client.GetAsync(uri, cancellationToken);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsByteArrayAsync(cancellationToken);
        }

        public async Task<LanguageManifestEntry[]> GetManifestLanguages(CancellationToken cancellationToken = default) =>
            (await GetSnapshot(cancellationToken)).Entries;

        public async Task<string?> GetContributionUrl(string language)
        {
            try
            {
                var snapshot = await GetSnapshot();
                var entry = snapshot.Entries.FirstOrDefault(e => string.Equals(e.Name, language, StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrEmpty(entry?.File)
                    || !Uri.TryCreate(snapshot.ManifestUri, entry.File, out var fileUri)
                    || !IsTrusted(fileUri))
                    return null;

                var path = fileUri.AbsolutePath.Split('/', 4, StringSplitOptions.RemoveEmptyEntries);
                return path.Length == 4
                    ? $"https://github.com/{path[0]}/{path[1]}/edit/{path[2]}/{path[3]}"
                    : null;
            }
            catch (Exception ex) when (
                ex is HttpRequestException
                || ex is TaskCanceledException
                || ex is InvalidOperationException
                || ex is JsonException)
            {
                // Upstream availability must not prevent editing local overrides.
                return null;
            }
        }

        public async Task<DownloadedLanguagePack> FetchLanguagePackFromRepository(string language)
        {
            var snapshot = await GetSnapshot();
            var entry = snapshot.Entries.FirstOrDefault(e =>
                string.Equals(e.Name, language, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"Language '{language}' was not found in the manifest.", nameof(language));

            if (string.IsNullOrEmpty(entry.File))
                throw new InvalidOperationException("Manifest entry is missing the 'File' field.");
            if (string.IsNullOrEmpty(entry.Sha))
                throw new InvalidOperationException("Manifest entry is missing the 'Sha' field.");

            var translationsBytes = await GetTrusted(new Uri(snapshot.ManifestUri, entry.File));
            var actualSha = Convert.ToHexString(SHA256.HashData(translationsBytes));
            if (!string.Equals(actualSha, entry.Sha, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    $"Downloaded language pack '{language}' SHA-256 mismatch: expected {entry.Sha}, got {actualSha}. The download may be corrupt or tampered with.");

            return new DownloadedLanguagePack
            {
                TranslationsJson = Encoding.UTF8.GetString(translationsBytes),
                Manifest = entry
            };
        }

        private static string UpdateCacheKey(string language) => $"translations.update.{language}";

        public async Task<bool> CheckForLanguagePackUpdateCached(string language, JObject metadata)
        {
            if (memoryCache.TryGetValue<bool>(UpdateCacheKey(language), out var cached))
                return cached;

            var updateAvailable = await CheckForLanguagePackUpdate(language, metadata);
            memoryCache.Set(UpdateCacheKey(language), updateAvailable, CacheLifetime);
            return updateAvailable;
        }

        public void InvalidateCache(string language)
        {
            memoryCache.Remove(UpdateCacheKey(language));
        }

        private async Task<bool> CheckForLanguagePackUpdate(string language, JObject metadata)
        {
            try
            {
                var snapshot = await GetSnapshot();
                var entry = snapshot.Entries.FirstOrDefault(e => string.Equals(e.Name, language, StringComparison.OrdinalIgnoreCase));
                if (entry is null || string.IsNullOrEmpty(entry.Sha))
                    return false;

                var localVersion = metadata["version"]?.ToString();
                if (string.IsNullOrEmpty(localVersion))
                    return true;

                return !string.Equals(entry.Sha, localVersion, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (
                ex is HttpRequestException
                || ex is TaskCanceledException
                || ex is InvalidOperationException
                || ex is JsonException)
            {
                return false;
            }
        }
    }
}
