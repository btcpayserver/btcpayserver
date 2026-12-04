#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Contracts;
using BTCPayServer.Abstractions.Extensions;
using BTCPayServer.Client.Models;
using BTCPayServer.Configuration;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using static BTCPayServer.Plugins.PluginService;

namespace BTCPayServer.Plugins.PluginManagement;

// API-only orchestration. The existing UI deliberately does not use this service.
public class PluginManagementService(
    PluginService plugins,
    IOptions<DataDirectories> directories,
    IHttpClientFactory httpClientFactory)
{
    public const string DownloadClientName = "PluginPackageDownload";
    public const long MaxPackageSize = 100 * 1024 * 1024;
    internal const long MaxExtractedSize = 500 * 1024 * 1024;
    private string PluginDir => directories.Value.PluginDir;

    internal static bool IsValidIdentifier(string? identifier) =>
        identifier is not null &&
        Regex.IsMatch(identifier, @"\A[A-Za-z0-9][A-Za-z0-9._-]{0,199}\z") &&
        !identifier.EndsWith('.') &&
        !new[] { "commands", "disabled", "plugin-failures", "plugin-failures.json" }.Contains(identifier, StringComparer.OrdinalIgnoreCase);

    internal static bool IsValidDownloadUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) &&
        string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Fragment);

    private string ValidateIdentifier(string identifier, bool mutation = true)
    {
        if (!IsValidIdentifier(identifier))
            throw new PluginManagementException(422, "invalid-plugin-id", "Invalid plugin identifier.", "pluginId");
        var system = plugins.LoadedPlugins.FirstOrDefault(p =>
            p.SystemPlugin && p.Identifier.Equals(identifier, StringComparison.OrdinalIgnoreCase));
        if (system is not null)
            throw new PluginManagementException(mutation ? 403 : 404, "system-plugin", "System plugins cannot be managed through this API.");
        return Snapshot().Plugins.FirstOrDefault(p => p.Identifier.Equals(identifier, StringComparison.OrdinalIgnoreCase))?.Identifier ?? identifier;
    }

    public Task<PluginManagementData> GetPlugins(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Snapshot());
    }

    public Task<PluginData> GetPlugin(string identifier, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        identifier = ValidateIdentifier(identifier, false);
        return Task.FromResult(Snapshot().Plugins.FirstOrDefault(p => p.Identifier.Equals(identifier, StringComparison.OrdinalIgnoreCase))
               ?? throw new PluginManagementException(404, "plugin-not-found", "The plugin is not present on this server."));
    }

    private PluginManagementData Snapshot()
    {
        var loaded = plugins.LoadedPlugins.ToDictionary(p => p.Identifier, StringComparer.OrdinalIgnoreCase);
        var pending = plugins.GetPendingCommands();
        var failures = plugins.GetPluginFailures();
        var disabledFile = Path.Combine(PluginDir, "disabled");
        var disabled = (File.Exists(disabledFile) ? File.ReadAllLines(disabledFile) : [])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var identifiers = loaded.Keys.Concat(disabled).Concat(failures.Keys).Concat(pending.Select(p => p.plugin));
        if (Directory.Exists(PluginDir))
            identifiers = identifiers.Concat(Directory.GetDirectories(PluginDir).Select(p => Path.GetFileName(p)))
                .Concat(Directory.GetFiles(PluginDir, "*.btcpay").Select(p => Path.GetFileNameWithoutExtension(p)));
        return new PluginManagementData
        {
            RestartRequired = pending.Length != 0,
            Plugins = identifiers.Where(IsValidIdentifier).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(id => !loaded.TryGetValue(id, out var p) || !p.SystemPlugin)
                .Order(StringComparer.OrdinalIgnoreCase)
                .Select(id =>
                {
                    loaded.TryGetValue(id, out var plugin);
                    var manifest = ReadManifest(Path.Combine(PluginDir, id, id + ".json"));
                    var staged = ReadManifest(Path.Combine(PluginDir, id + ".json"));
                    failures.TryGetValue(id, out var failure);
                    return new PluginData
                    {
                        Identifier = id,
                        Name = plugin?.Name ?? manifest?.Name,
                        Present = Directory.Exists(Path.Combine(PluginDir, id)),
                        Staged = File.Exists(Path.Combine(PluginDir, id + ".btcpay")),
                        Loaded = plugin is not null,
                        Disabled = disabled.Contains(id),
                        Version = manifest?.Version?.ToString() ?? plugin?.Version?.ToString(),
                        LoadedVersion = plugin?.Version?.ToString(),
                        StagedVersion = staged?.Version?.ToString(),
                        Dependencies = (plugin?.Dependencies ?? manifest?.Dependencies)?.Select(d =>
                            new PluginDependencyData { Identifier = d.Identifier, Condition = d.Condition }).ToArray(),
                        PendingActions = pending.Where(p => p.plugin.Equals(id, StringComparison.OrdinalIgnoreCase)).Select(p => p.command).ToArray(),
                        Failure = failure is null ? null : new PluginFailureData
                        {
                            Timestamp = failure.Timestamp,
                            PluginVersion = failure.PluginVersion?.ToString(),
                            BTCPayVersion = failure.BTCPayVersion,
                            Phase = failure.Phase.ToString(),
                            Attribution = failure.Attribution.ToString(),
                            Details = failure.Details
                        }
                    };
                }).ToArray()
        };
    }

    private static AvailablePlugin? ReadManifest(string path)
    {
        if (!File.Exists(path)) return null;
        try { return JsonConvert.DeserializeObject<AvailablePlugin>(File.ReadAllText(path)); }
        catch (JsonException) { return null; }
    }

    public async Task<PluginManagementData> Install(string identifier, InstallPluginRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        identifier = ValidateIdentifier(identifier);
        if (request.DownloadUrl is not null)
        {
            if (!IsValidDownloadUrl(request.DownloadUrl))
                throw new PluginManagementException(422, "invalid-download-url", "Use an absolute HTTP(S) URL without credentials or a fragment.", "downloadUrl");
            if (request.Version is not null)
                throw new PluginManagementException(422, "invalid-version", "Version is only supported for catalog installations.", "version");
            using var client = httpClientFactory.CreateClient(DownloadClientName);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            var uri = new Uri(request.DownloadUrl);
            for (var redirects = 0; ; redirects++)
            {
                using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Redirect or
                    HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
                {
                    var location = response.Headers.Location;
                    if (redirects >= 5 || location is null ||
                        !Uri.TryCreate(uri, location, out var next) || !IsValidDownloadUrl(next.AbsoluteUri) ||
                        (uri.Scheme == Uri.UriSchemeHttps && next.Scheme != Uri.UriSchemeHttps))
                        throw new PluginManagementException(400, "invalid-plugin-redirect", "The package download returned an unsupported redirect.");
                    uri = next;
                    continue;
                }
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength > MaxPackageSize)
                    throw new PluginManagementException(422, "plugin-package-too-large", "The package exceeds 100 MiB.", "downloadUrl");
                await using var source = await response.Content.ReadAsStreamAsync(timeout.Token);
                try { await StageArchive(identifier, source, timeout.Token); }
                catch (PluginManagementException ex) when (ex.ValidationPath == "file")
                {
                    throw new PluginManagementException(ex.StatusCode, ex.Code, ex.Message, "downloadUrl");
                }
                return Snapshot();
            }
        }

        if (request.Version is not null && !Version.TryParse(request.Version, out _))
            throw new PluginManagementException(422, "invalid-version", "Invalid plugin version.", "version");
        await InstallCatalog(identifier, request.Version, cancellationToken);
        return Snapshot();
    }

    private async Task InstallCatalog(string identifier, string? version, CancellationToken cancellationToken)
    {
        var selected = new Dictionary<string, AvailablePlugin>(StringComparer.OrdinalIgnoreCase);
        var resolving = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await Resolve(identifier, version, null);
        var projected = plugins.LoadedPlugins.ToDictionary(p => p.Identifier,
            p => (p.Version, p.Dependencies), StringComparer.OrdinalIgnoreCase);
        foreach (var (command, id) in plugins.GetPendingCommands())
        {
            if (!IsValidIdentifier(id)) continue;
            if (command is "delete" or "disable")
                projected.Remove(id);
            else if (plugins.GetPendingPluginManifest(command, id) is { } manifest)
                projected[id] = (manifest.Version, manifest.Dependencies);
        }
        foreach (var candidate in selected.Values)
            projected[candidate.Identifier] = (candidate.Version, candidate.Dependencies);
        var versions = projected.ToDictionary(p => p.Key, p => p.Value.Version, StringComparer.OrdinalIgnoreCase);
        // Updates no longer implicitly enable disabled plugins. Do not count them
        // as available dependencies for another selected plugin.
        foreach (var disabled in Snapshot().Plugins.Where(p => p.Disabled && selected.ContainsKey(p.Identifier)))
            versions.Remove(disabled.Identifier);
        foreach (var candidate in selected.Values)
            if (!PluginManager.DependenciesMet(candidate.Dependencies ?? [], versions))
                throw new PluginManagementException(400, "plugin-dependency-error", $"The dependencies of {candidate.Identifier} cannot be satisfied.");
        var order = projected.Keys.Select(id => id.ToUpperInvariant()).ToArray().TopologicalSort(id =>
                (projected[id].Dependencies ?? []).Select(d => d.Identifier.ToUpperInvariant()))
            .Where(selected.ContainsKey).Select(id => selected[id]).ToArray();

        // Check every affected plugin before any download can overwrite staged files.
        var download = order.Where(p => !HasIdenticalInstall(p.Identifier, p.Version)).ToArray();
        var attempted = new List<string>();
        try
        {
            foreach (var candidate in download)
            {
                attempted.Add(candidate.Identifier);
                await plugins.DownloadResolvedPlugin(candidate.Identifier, candidate, cancellationToken);
            }
            foreach (var candidate in download)
                QueueInstall(candidate.Identifier);
        }
        catch
        {
            // No transactional rollback is promised, but remove unqueued partial downloads.
            foreach (var id in attempted.Where(id => !plugins.GetPendingCommands().Any(p => p.plugin.Equals(id, StringComparison.OrdinalIgnoreCase))))
            {
                File.Delete(Path.Combine(PluginDir, id + ".btcpay"));
                File.Delete(Path.Combine(PluginDir, id + ".json"));
            }
            throw;
        }

        async Task Resolve(string id, string? requestedVersion, VersionCondition? condition)
        {
            id = ValidateIdentifier(id);
            if (selected.TryGetValue(id, out var existing))
            {
                if (condition?.IsFulfilled(existing.Version) == false)
                    throw new PluginManagementException(400, "plugin-dependency-error", $"The selected version of {id} does not satisfy {condition}.");
                return;
            }
            if (!resolving.Add(id))
                throw new PluginManagementException(400, "plugin-dependency-error", $"Plugin dependency cycle involving {id}.");
            AvailablePlugin manifest;
            try { manifest = await plugins.ResolveRemotePlugin(id, requestedVersion, condition, cancellationToken); }
            catch (InvalidDataException)
            {
                throw new PluginManagementException(503, "invalid-plugin-metadata", "The catalog returned invalid plugin metadata.");
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                throw new PluginManagementException(404, "plugin-not-found", $"The catalog does not contain the requested plugin {id}.");
            }
            // Never use an unchecked catalog identifier in filesystem paths.
            manifest.Identifier = ValidateIdentifier(manifest.Identifier);
            if ((manifest.Dependencies ?? []).Any(dep => dep is null || !IsValidIdentifier(dep.Identifier)))
                throw new PluginManagementException(503, "invalid-plugin-metadata", "The catalog returned invalid plugin dependencies.");
            foreach (var dep in manifest.Dependencies ?? [])
            {
                if (PluginManager.DependencyMet(dep, plugins.Installed)) continue;
                if (dep.Identifier.Equals("BTCPayServer", StringComparison.OrdinalIgnoreCase) ||
                    dep.ParseCondition() is VersionCondition.Not)
                    throw new PluginManagementException(400, "plugin-dependency-error", $"The dependency {dep} cannot be satisfied.");
                await Resolve(dep.Identifier, null, dep.ParseCondition());
            }
            resolving.Remove(id);
            selected.Add(id, manifest);
        }
    }

    private bool HasIdenticalInstall(string identifier, Version? version = null, string? archivePath = null)
    {
        var pending = plugins.GetPendingCommands().Where(p => p.plugin.Equals(identifier, StringComparison.OrdinalIgnoreCase)).Select(p => p.command).ToArray();
        if (pending.Length == 0) return false;
        var staged = Path.Combine(PluginDir, identifier + ".btcpay");
        var install = pending.SequenceEqual(new[] { "install" }) || pending.SequenceEqual(new[] { "install", "disable" });
        if (install && File.Exists(staged))
        {
            if (version is not null && ReadManifest(Path.Combine(PluginDir, identifier + ".json"))?.Version == version)
                return true;
            if (archivePath is not null)
            {
                using var first = File.OpenRead(staged);
                using var second = File.OpenRead(archivePath);
                if (SHA256.HashData(first).SequenceEqual(SHA256.HashData(second))) return true;
            }
        }
        throw Conflict(identifier);
    }

    private void QueueInstall(string identifier)
    {
        var disabled = Snapshot().Plugins.Any(p => p.Identifier.Equals(identifier, StringComparison.OrdinalIgnoreCase) && p.Disabled);
        Directory.CreateDirectory(PluginDir);
        PluginManager.QueueCommands(PluginDir, disabled
            ? [("install", identifier), ("disable", identifier)]
            : [("install", identifier)]);
    }

    public async Task<PluginManagementData> Upload(string identifier, string filename, Stream source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        identifier = ValidateIdentifier(identifier);
        if (!string.Equals(filename, identifier + ".btcpay", StringComparison.OrdinalIgnoreCase))
            throw new PluginManagementException(422, "invalid-plugin-filename", "The filename must match pluginId.btcpay without a path.", "file");
        await StageArchive(identifier, source, cancellationToken);
        return Snapshot();
    }

    private async Task StageArchive(string identifier, Stream source, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(PluginDir);
        var temporary = Path.Combine(PluginDir, $".{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var target = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                await CopyBounded(source, target, MaxPackageSize, cancellationToken);
                target.Position = 0;
                await ValidateArchive(target, identifier, cancellationToken);
            }
            if (HasIdenticalInstall(identifier, archivePath: temporary)) return;
            File.Move(temporary, Path.Combine(PluginDir, identifier + ".btcpay"), true);
            // An archive-only upload must not inherit an unrelated staged catalog manifest.
            File.Delete(Path.Combine(PluginDir, identifier + ".json"));
            QueueInstall(identifier);
        }
        finally { File.Delete(temporary); }
    }

    internal static async Task ValidateArchive(Stream stream, string identifier, CancellationToken cancellationToken)
    {
        try
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            if (archive.Entries.Count is 0 or > 10000)
                throw new InvalidDataException("The archive must contain between 1 and 10000 entries.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var remaining = MaxExtractedSize;
            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName;
                if (name.StartsWith('/') || name.Contains('\\') || name.Contains(':') ||
                    name.Any(char.IsControl) || name.TrimEnd('/').Split('/').Any(p => p is "" or "." or "..") ||
                    !names.Add(name.TrimEnd('/')) || ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000)
                    throw new InvalidDataException("The archive contains unsafe or duplicate entry paths.");
                var parts = name.TrimEnd('/').Split('/');
                for (var i = 1; i < parts.Length; i++)
                {
                    var parent = string.Join('/', parts.Take(i));
                    if (files.Contains(parent))
                        throw new InvalidDataException("An archive file conflicts with a directory path.");
                    directories.Add(parent);
                }
                if (name.EndsWith('/')) directories.Add(name.TrimEnd('/'));
                else
                {
                    if (directories.Contains(name))
                        throw new InvalidDataException("An archive file conflicts with a directory path.");
                    files.Add(name);
                }
                if (entry.Length > remaining)
                    throw new InvalidDataException("The extracted archive exceeds 500 MiB.");
                await using var content = entry.Open();
                remaining -= await CopyBounded(content, Stream.Null, remaining, cancellationToken);
            }
            if (!archive.Entries.Any(e => e.FullName == identifier + ".dll"))
                throw new InvalidDataException($"The archive must contain {identifier}.dll at its root.");
        }
        catch (InvalidDataException ex)
        {
            throw new PluginManagementException(422, "invalid-plugin-package", ex.Message, "file");
        }
    }

    private static async Task<long> CopyBounded(Stream source, Stream target, long limit, CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) != 0)
        {
            total += read;
            if (total > limit)
                throw new PluginManagementException(422, "plugin-package-too-large", "The package exceeds the permitted size.", "file");
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        return total;
    }

    public Task<PluginManagementData> Change(string identifier, string action, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        identifier = ValidateIdentifier(identifier);
        var state = Snapshot().Plugins.FirstOrDefault(p => p.Identifier.Equals(identifier, StringComparison.OrdinalIgnoreCase));
        if (action == "cancel")
        {
            Directory.CreateDirectory(PluginDir);
            plugins.CancelCommands(identifier);
            return Task.FromResult(Snapshot());
        }
        if (state?.PendingActions.Length > 0)
        {
            if (state.PendingActions.SequenceEqual(new[] { action })) return Task.FromResult(Snapshot());
            throw Conflict(identifier);
        }
        if (state is null || (!state.Present && !state.Loaded))
            throw new PluginManagementException(404, "plugin-not-found", "The plugin is not installed on this server.");
        if (action is "delete" or "disable")
            AssertNoDependents(identifier, action == "delete");
        if ((action == "disable" && state.Disabled) || (action == "enable" && !state.Disabled))
            return Task.FromResult(Snapshot());
        Directory.CreateDirectory(PluginDir);
        if (action == "delete") plugins.UninstallPlugin(identifier);
        else PluginManager.QueueCommands(PluginDir, (action, identifier));
        return Task.FromResult(Snapshot());
    }

    private void AssertNoDependents(string identifier, bool removing)
    {
        var blockers = Snapshot().Plugins.Where(p =>
        {
            if (p.Identifier.Equals(identifier, StringComparison.OrdinalIgnoreCase) ||
                p.PendingActions.LastOrDefault() == "delete") return false;
            if (!removing && (p.PendingActions.LastOrDefault() == "disable" ||
                (p.Disabled && !p.PendingActions.Contains("enable") && !p.PendingActions.Contains("install")))) return false;
            var manifest = p.PendingActions.Contains("install")
                ? ReadManifest(Path.Combine(PluginDir, p.Identifier + ".json")) : null;
            return manifest is not null
                ? (manifest.Dependencies ?? []).Any(Required)
                : (p.Dependencies ?? []).Any(d => d.Identifier.Equals(identifier, StringComparison.OrdinalIgnoreCase) &&
                    new IBTCPayServerPlugin.PluginDependency { Condition = d.Condition }.ParseCondition() is not VersionCondition.Not);
        }).Select(p => p.Identifier).ToArray();
        if (blockers.Length != 0)
            throw new PluginManagementException(409, "plugin-required", $"The plugin is required by: {string.Join(", ", blockers)}.");
        return;

        bool Required(IBTCPayServerPlugin.PluginDependency dep) =>
            dep.Identifier.Equals(identifier, StringComparison.OrdinalIgnoreCase) && dep.ParseCondition() is not VersionCondition.Not;
    }

    private static PluginManagementException Conflict(string identifier) =>
        new(409, "plugin-pending-conflict", $"Cancel the pending changes for {identifier} before staging a different action or version.");
}

public class PluginManagementException(int statusCode, string code, string message, string? validationPath = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
    public string? ValidationPath { get; } = validationPath;
}
