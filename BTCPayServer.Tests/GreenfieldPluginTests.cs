using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Models;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using BTCPayServer.Configuration;
using BTCPayServer.Plugins;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace BTCPayServer.Tests;

public class GreenfieldPluginTests(ITestOutputHelper helper) : UnitTestBase(helper)
{
    [Fact(Timeout = TestUtils.TestTimeout)]
    [Trait("Integration", "Integration")]
    public async Task PluginApiPermissionsValidationAndRestartLifecycle()
    {
        using var tester = CreateServerTester(newDb: true);
        tester.PayTester.PluginDir = Path.Combine(TestUtils.TestDirectory, tester.Scope, "pay", "plugins");
        Directory.CreateDirectory(tester.PayTester.PluginDir);
        await tester.StartAsync();
        var admin = tester.NewAccount();
        await admin.GrantAccessAsync(isAdmin: true);
        var read = await admin.CreateClient(Policies.CanViewPlugins);
        var manage = await admin.CreateClient(Policies.CanManagePlugins);
        var serverManage = await admin.CreateClient(Policies.CanModifyServerSettings);
        var other = await admin.CreateClient(Policies.CanViewProfile);
        await AssertEx.AssertHttpError(401, () => new BTCPayServerClient(tester.PayTester.ServerUri).GetPlugins());
        await AssertEx.AssertPermissionError(Policies.CanViewPlugins, () => other.GetPlugins());
        await AssertEx.AssertPermissionError(Policies.CanManagePlugins, () => read.RestartServer());
        await AssertEx.AssertPermissionError(Policies.CanManagePlugins, () => read.InstallPlugin("TestPlugin", new()));
        await AssertEx.AssertPermissionError(Policies.CanManagePlugins, () => read.DisablePlugin("TestPlugin"));
        await AssertEx.AssertPermissionError(Policies.CanManagePlugins, () => read.EnablePlugin("TestPlugin"));
        await AssertEx.AssertPermissionError(Policies.CanManagePlugins, () => read.UninstallPlugin("TestPlugin"));
        await AssertEx.AssertPermissionError(Policies.CanManagePlugins, () => read.CancelPluginChanges("TestPlugin"));
        Assert.Empty((await manage.GetPlugins()).Plugins);
        Assert.Empty((await serverManage.GetPlugins()).Plugins);

        var accountClient = await admin.CreateClient();
        var scopedKey = await accountClient.CreateAPIKey(new()
        {
            Permissions = [Permission.Create(Policies.Unrestricted, admin.StoreId)]
        });
        await AssertEx.AssertPermissionError(Policies.CanViewPlugins, () => admin.CreateClientFromAPIKey(scopedKey.ApiKey).GetPlugins());
        var user = tester.NewAccount();
        await user.GrantAccessAsync();
        var userKey = await accountClient.CreateAPIKey(user.UserId, new()
        {
            Permissions = [Permission.Create(Policies.CanManagePlugins)]
        });
        await AssertEx.AssertHttpError(403, () => user.CreateClientFromAPIKey(userKey.ApiKey).GetPlugins());

        await AssertEx.AssertApiError(404, "plugin-not-found", () => read.GetPlugin("Missing"));
        await AssertEx.AssertApiError(403, "system-plugin", () => manage.DisablePlugin("BTCPayServer"));
        await AssertEx.AssertValidationError(["version"], () => manage.InstallPlugin("TestPlugin", new() { Version = "invalid" }));
        await AssertEx.AssertValidationError(["downloadUrl"], () => manage.InstallPlugin("TestPlugin", new() { DownloadUrl = "file:///etc/passwd" }));
        await AssertEx.AssertApiError(503, "plugin-source-unavailable", () =>
            manage.InstallPlugin("TestPlugin", new() { DownloadUrl = "http://127.0.0.1:1/package.btcpay" }));

        const string id = "BTCPayServer.Tests.ApiManagedPlugin";
        var pluginDir = tester.PayTester.GetService<IOptions<DataDirectories>>().Value.PluginDir;
        var archivePath = Path.Combine(Path.GetDirectoryName(pluginDir)!, id + ".btcpay");
        await File.WriteAllBytesAsync(archivePath, [1, 2, 3]);
        await AssertEx.AssertPermissionError(Policies.CanManagePlugins, () => read.UploadPlugin(id, archivePath));
        await AssertEx.AssertValidationError(["file"], () => manage.UploadPlugin(id, archivePath));
        CreatePackage(archivePath, id);

        var staged = await serverManage.UploadPlugin(id, archivePath);
        Assert.True(staged.RestartRequired);
        var plugin = Assert.Single(staged.Plugins);
        Assert.False(plugin.Loaded);
        Assert.False(plugin.Present);
        Assert.True(plugin.Staged);
        Assert.Null(plugin.StagedVersion);
        Assert.Equal(new[] { "install" }, plugin.PendingActions);
        Assert.Single((await manage.UploadPlugin(id, archivePath)).Plugins);
        await AssertEx.AssertApiError(409, "plugin-pending-conflict", () => manage.EnablePlugin(id));

        await tester.PayTester.RestartAsync();
        plugin = await read.GetPlugin(id);
        Assert.True(plugin.Loaded);
        Assert.False(plugin.Staged);
        Assert.Equal("1.2.3", plugin.LoadedVersion);
        Assert.False((await read.GetPlugins()).RestartRequired);

        await manage.DisablePlugin(id);
        Assert.True((await read.GetPlugin(id)).Loaded);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (tester.PayTester.GetService<IHostApplicationLifetime>().ApplicationStopping.Register(() => stopped.TrySetResult()))
        {
            await serverManage.RestartServer();
            await stopped.Task.WaitAsync(TimeSpan.FromSeconds(15));
        }
        await tester.PayTester.RestartAsync();
        plugin = await read.GetPlugin(id);
        Assert.True(plugin.Disabled);
        Assert.False(plugin.Loaded);
        var failureTime = DateTimeOffset.FromUnixTimeSeconds(1700000000);
        await File.WriteAllTextAsync(Path.Combine(pluginDir, "plugin-failures.json"), JsonConvert.SerializeObject(
            new System.Collections.Generic.Dictionary<string, PluginFailureDiagnostic>
            {
                [id] = new()
                {
                    PluginIdentifier = id, Timestamp = failureTime, PluginVersion = new Version(1, 2, 3),
                    BTCPayVersion = "2.4.7",
                    Phase = PluginLifecyclePhase.RuntimeRequest, Details = "Synthetic diagnostic",
                    Attribution = PluginFailureAttribution.PossiblyInvolvedCulpritUnknown
                }
            }));
        plugin = await read.GetPlugin(id);
        Assert.Equal(failureTime, plugin.Failure.Timestamp);
        Assert.Equal("RuntimeRequest", plugin.Failure.Phase);
        Assert.Equal("PossiblyInvolvedCulpritUnknown", plugin.Failure.Attribution);
        Assert.Equal("Synthetic diagnostic", plugin.Failure.Details);
        var raw = await read.SendHttpRequest<JObject>($"api/v1/server/plugins/{id}");
        Assert.Equal(JTokenType.Integer, raw["failure"]!["timestamp"]!.Type);
        Assert.Equal("2.4.7", raw["failure"]!["btcpayVersion"]!.Value<string>());

        staged = await manage.UploadPlugin(id, archivePath);
        Assert.Equal(new[] { "install", "disable" }, Assert.Single(staged.Plugins).PendingActions);
        await tester.PayTester.RestartAsync();
        Assert.True((await read.GetPlugin(id)).Disabled);
        await manage.EnablePlugin(id);
        await manage.CancelPluginChanges(id);
        Assert.False((await read.GetPlugins()).RestartRequired);
        await manage.UninstallPlugin(id);
        await tester.PayTester.RestartAsync();
        Assert.Empty((await read.GetPlugins()).Plugins);
        Assert.False(Directory.Exists(Path.Combine(pluginDir, id)));

        // Archive preflight deliberately does not execute or validate assemblies.
        // A structurally valid package can still fail at startup and be disabled.
        const string broken = "BTCPayServer.Tests.BrokenApiPlugin";
        var brokenPath = Path.Combine(Path.GetDirectoryName(pluginDir)!, broken + ".btcpay");
        using (var file = File.Create(brokenPath))
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(archive.CreateEntry(broken + ".dll").Open()))
            await writer.WriteAsync("Invalid assembly");
        await manage.UploadPlugin(broken, brokenPath);
        await Assert.ThrowsAsync<ConfigException>(() => tester.PayTester.RestartAsync());
        await tester.PayTester.RestartAsync();
        plugin = await read.GetPlugin(broken);
        Assert.True(plugin.Disabled);
        Assert.False(plugin.Loaded);
        Assert.Equal("AssemblyLoad", plugin.Failure.Phase);
        Assert.NotEmpty(plugin.Failure.Details);
        await manage.UninstallPlugin(broken);
    }

    private static void CreatePackage(string path, string identifier)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
            .Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p))
            .Append(MetadataReference.CreateFromFile(typeof(BaseBTCPayServerPlugin).Assembly.Location));
        var compilation = CSharpCompilation.Create(identifier,
            [CSharpSyntaxTree.ParseText($$"""
                using System;
                using BTCPayServer.Abstractions.Models;
                public class ManagedPlugin : BaseBTCPayServerPlugin
                {
                    public override string Identifier => "{{identifier}}";
                    public override Version Version => new Version(1, 2, 3);
                }
                """)],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var assembly = new MemoryStream();
        var result = compilation.Emit(assembly);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        using var file = File.Create(path);
        using var archive = new ZipArchive(file, ZipArchiveMode.Create);
        using var entry = archive.CreateEntry(identifier + ".dll").Open();
        assembly.Position = 0;
        assembly.CopyTo(entry);
    }
}
