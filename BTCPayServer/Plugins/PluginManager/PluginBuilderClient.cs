using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BTCPayServer.Plugins
{
    public class PublishedVersion
    {
        public class BuildInfoClass
        {
            public string gitCommit { get; set; }
            public string pluginDir { get; set; }
            public string gitRepository { get; set; }
#nullable enable
            static Regex GithubRepositoryRegex = new Regex("^https://(www\\.)?github\\.com/([^/]+)/([^/]+)/?");
            public record GithubRepository(string Owner, string RepositoryName)
            {
                public string? GetSourceUrl(string commit, string pluginDir)
                {
                    if (commit is null)
                        return null;
                    return $"https://github.com/{Owner}/{RepositoryName}/tree/{commit}/{pluginDir}";
                }
            }
            public GithubRepository? GetGithubRepository()
            {
                if (gitRepository is null)
                    return null;
                var match = GithubRepositoryRegex.Match(gitRepository);
                if (!match.Success)
                    return null;
                return new GithubRepository(match.Groups[2].Value, match.Groups[3].Value);
            }
#nullable restore
            [JsonExtensionData]
            public IDictionary<string, JToken> AdditionalData { get; set; }
        }
        public string ProjectSlug { get; set; }
        public long BuildId { get; set; }
        public BuildInfoClass BuildInfo { get; set; }
        public JObject ManifestInfo { get; set; }
        public string Documentation { get; set; }
        public string Changelog { get; set; }
    }

    public record InstalledPluginRequest(string Identifier, string Version);

    public class PluginBuilderClient(HttpClient httpClient)
    {
        public HttpClient HttpClient { get; } = httpClient;

        internal static Uri NormalizeBaseAddress(Uri baseAddress)
        {
            var baseUrl = baseAddress.GetLeftPart(UriPartial.Path);
            return new Uri(
                baseUrl.EndsWith("/", StringComparison.Ordinal) ? baseUrl : baseUrl + '/',
                UriKind.Absolute);
        }

        static JsonSerializerSettings serializerSettings = new() { ContractResolver = new Newtonsoft.Json.Serialization.CamelCasePropertyNamesContractResolver() };
        public async Task<PublishedVersion> GetDirectoryPluginBySlug(string pluginSlug, string btcpayVersion, bool includePreRelease = false)
        {
            var queryString = $"?includePreRelease={includePreRelease}";
            if (btcpayVersion is not null)
                queryString += $"&btcpayVersion={Uri.EscapeDataString(btcpayVersion)}";

            var result = await HttpClient.GetStringAsync(
                $"api/v1/plugins/directory/{Uri.EscapeDataString(pluginSlug)}{queryString}");
            return JsonConvert.DeserializeObject<PublishedVersion>(result, serializerSettings)
                   ?? throw new InvalidOperationException();
        }

        public Task<PublishedVersion> GetPlugin(string pluginSlug, string version) =>
            GetPlugin(pluginSlug, version, CancellationToken.None);

        public async Task<PublishedVersion> GetPlugin(string pluginSlug, string version, CancellationToken cancellationToken)
        {
            try
            {
                var result = await HttpClient.GetStringAsync($"api/v1/plugins/{pluginSlug}/versions/{version}", cancellationToken);
                return JsonConvert.DeserializeObject<PublishedVersion>(result, serializerSettings);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return null;
            }
        }

        public Task<PublishedVersion[]> GetPluginVersionsForDownload(string identifier, string btcpayVersion, bool includePreRelease = false, bool includeAllVersions = false) =>
            GetPluginVersionsForDownload(identifier, btcpayVersion, includePreRelease, includeAllVersions, CancellationToken.None);

        public async Task<PublishedVersion[]> GetPluginVersionsForDownload(string identifier, string btcpayVersion, bool includePreRelease, bool includeAllVersions, CancellationToken cancellationToken)
        {
            var queryString = $"?btcpayVersion={btcpayVersion}&includePreRelease={includePreRelease}&includeAllVersions={includeAllVersions}";
            var url = $"api/v1/plugins/{Uri.EscapeDataString(identifier)}{queryString}";

            var result = await HttpClient.GetStringAsync(url, cancellationToken);
            return JsonConvert.DeserializeObject<PublishedVersion[]>(result, serializerSettings)
                   ?? throw new InvalidOperationException();
        }

        public async Task<PublishedVersion[]> GetInstalledPluginsUpdates(
            string btcpayVersion,
            bool includePreRelease,
            IEnumerable<InstalledPluginRequest> plugins,
            CancellationToken cancellationToken = default)
        {
            var queryString = $"?includePreRelease={includePreRelease}";
            if (!string.IsNullOrWhiteSpace(btcpayVersion))
                queryString += $"&btcpayVersion={Uri.EscapeDataString(btcpayVersion)}";

            var json = JsonConvert.SerializeObject(plugins, serializerSettings);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");

            using var resp = await HttpClient.PostAsync($"api/v1/plugins/updates{queryString}", content, cancellationToken);
            resp.EnsureSuccessStatusCode();

            var body = await resp.Content.ReadAsStringAsync(cancellationToken);
            var result = JsonConvert.DeserializeObject<PublishedVersion[]>(body, serializerSettings);

            if (result is null)
                throw new JsonException("Plugin updates response deserialized to null.");

            return result;
        }
    }
}
