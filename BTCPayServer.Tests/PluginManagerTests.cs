using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Contracts;
using BTCPayServer.Abstractions.Models;
using BTCPayServer.Configuration;
using BTCPayServer.Plugins;
using BTCPayServer.Plugins.PluginManagement;
using BTCPayServer.Plugins.PluginManagement.Controllers;
using BTCPayServer.Plugins.PluginManagement.Models;
using BTCPayServer.Services;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using NBitcoin;
using Newtonsoft.Json;
using Xunit;

namespace BTCPayServer.Tests
{
    [Trait("Fast", "Fast")]
    public class PluginManagerTests : UnitTestBase
    {
        public PluginManagerTests(ITestOutputHelper helper) : base(helper)
        {
        }

        [Fact]
        public async Task InstalledPluginsViewModel_UnifiesPluginsCaseInsensitivelyAndOrdersByName()
        {
            var activeRemote = MakeAvailablePlugin("ACTIVEPLUGIN", "1.0.0");
            activeRemote.Name = "Remote name must not replace the local name";
            var disabledRemote = MakeAvailablePlugin("disabledplugin", "1.0.0");
            disabledRemote.Name = "Alpha Remote";

            var model = await CreateInstalledPluginsViewModel(
                disabled: new Dictionary<string, Version>
                {
                    ["DisabledPlugin"] = new(1, 0, 0),
                    ["FallbackPlugin"] = null
                },
                allAvailable: [activeRemote, disabledRemote],
                loadedPlugins: [MakeNamedLoadedPlugin("ActivePlugin", "Zulu Local")],
                command: ("disable", "activeplugin"));

            Assert.Equal(3, model.Plugins.Count);
            Assert.Equal(
                ["DisabledPlugin", "FallbackPlugin", "ActivePlugin"],
                model.Plugins.Select(plugin => plugin.Identifier));
            Assert.Equal(
                ["Alpha Remote", "FallbackPlugin", "Zulu Local"],
                model.Plugins.Select(plugin => plugin.Name));

            var active = Assert.Single(model.Plugins, plugin => plugin.Identifier == "ActivePlugin");
            Assert.Equal("https://plugins.example/builder/public/plugins/activeplugin", active.PluginDetailsUrl);
            Assert.True(active.IsActive);
            Assert.False(active.IsDisabled);
            Assert.Equal(PluginPendingAction.Disable, active.PendingAction);
            var localOnly = Assert.Single(model.Plugins, plugin => plugin.Identifier == "FallbackPlugin");
            Assert.Null(localOnly.PluginDetailsUrl);
        }

        [Fact]
        public async Task InstalledPluginsViewModel_ExposesDisabledPluginUpdate()
        {
            var update = MakeAvailablePlugin("testplugin", "1.1.0", ("MissingDependency", ">=1.0.0"));
            update.Name = "Test Plugin";
            var model = await CreateInstalledPluginsViewModel(
                disabled: new Dictionary<string, Version> { ["TestPlugin"] = new(1, 0, 0) },
                allAvailable: [update]);

            var plugin = Assert.Single(model.Plugins);
            Assert.Equal("TestPlugin", plugin.Identifier);
            Assert.Equal("Test Plugin", plugin.Name);
            Assert.Equal(new Version(1, 0, 0), plugin.InstalledVersion);
            Assert.Equal(new Version(1, 1, 0), plugin.AvailableVersion);
            Assert.Null(plugin.UpdateReleaseNotes);
            Assert.False(plugin.IsActive);
            Assert.True(plugin.IsDisabled);
            Assert.False(plugin.UpdateDependenciesMet);
            Assert.True(plugin.CanUninstall);
        }

        [Theory]
        [InlineData("1.0.0", "1.0.0")]
        [InlineData("1.0.0", null)]
        [InlineData(null, "1.1.0")]
        public async Task InstalledPluginsViewModel_DoesNotOfferInvalidDisabledPluginUpdate(
            string installedVersion,
            string remoteVersion)
        {
            var model = await CreateInstalledPluginsViewModel(
                disabled: new Dictionary<string, Version>
                {
                    ["TestPlugin"] = installedVersion is null ? null : Version.Parse(installedVersion)
                },
                allAvailable: remoteVersion is null ? [] : [MakeAvailablePlugin("TestPlugin", remoteVersion)]);

            var plugin = Assert.Single(model.Plugins);
            Assert.Equal(installedVersion is null ? null : Version.Parse(installedVersion), plugin.InstalledVersion);
            Assert.Null(plugin.AvailableVersion);
            Assert.True(plugin.IsDisabled);
        }

        [Fact]
        public async Task InstalledPluginsViewModel_UsesNewestUpdateForActivePlugin()
        {
            var olderUpdate = MakeAvailablePlugin("TestPlugin", "1.1.0");
            olderUpdate.ReleaseNotes = "Older release notes";
            var newestUpdate = MakeAvailablePlugin("testplugin", "1.3.0");
            newestUpdate.ReleaseNotes = "Latest release notes";
            var model = await CreateInstalledPluginsViewModel(
                loadedPlugins: [MakeLoadedPlugin("TestPlugin")],
                allAvailable:
                [
                    olderUpdate,
                    newestUpdate,
                    MakeAvailablePlugin("TestPlugin", "1.2.0")
                ]);

            var plugin = Assert.Single(model.Plugins);
            Assert.Equal(new Version(1, 0, 0), plugin.InstalledVersion);
            Assert.Equal(new Version(1, 3, 0), plugin.AvailableVersion);
            Assert.Equal("Latest release notes", plugin.UpdateReleaseNotes);
            Assert.True(plugin.IsActive);
            Assert.False(plugin.IsDisabled);
            Assert.True(plugin.UpdateDependenciesMet);
            Assert.True(plugin.CanUninstall);
        }

        [Fact]
        public void PluginVersionSelection_UsesRequestedCompatibleVersion()
        {
            var selectedVersion = PluginService.SelectCompatiblePluginVersion(
                "TestPlugin",
                "1.5.0",
                null,
                [
                    MakeAvailablePlugin("TestPlugin", "1.5.0"),
                    MakeAvailablePlugin("TestPlugin", "1.4.0")
                ]);

            Assert.Equal(new Version(1, 5, 0), selectedVersion);
        }

        [Fact]
        public void PluginVersionSelection_RejectsRequestedVersionOutsideCompatibleSet()
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                PluginService.SelectCompatiblePluginVersion(
                    "TestPlugin",
                    "2.0.0",
                    null,
                    [MakeAvailablePlugin("TestPlugin", "1.5.0")]));

            Assert.Contains("not compatible", ex.Message);
        }

        [Fact]
        public void PluginVersionSelection_DoesNotUseVersionsFromOtherIdentifiers()
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                PluginService.SelectCompatiblePluginVersion(
                    "TestPlugin",
                    "2.0.0",
                    null,
                    [
                        MakeAvailablePlugin("OtherPlugin", "2.0.0"),
                        MakeAvailablePlugin("TestPlugin", "1.5.0")
                    ]));

            Assert.Contains("not compatible", ex.Message);
        }

        [Fact]
        public async Task DownloadRemotePlugin_RejectsManifestIdentifierMismatch()
        {
            using var httpClient = new HttpClient(new TestHttpMessageHandler(request =>
            {
                var path = request.RequestUri!.AbsolutePath;
                if (path == "/api/v1/plugins/TestPlugin")
                {
                    return TestHttpMessageHandler.JsonResponse("""
                                                               [{
                                                                   "projectSlug": "test-plugin",
                                                                   "buildId": 1,
                                                                   "manifestInfo": {
                                                                       "identifier": "TestPlugin",
                                                                       "name": "Test Plugin",
                                                                       "version": "1.5.0"
                                                                   },
                                                                   "buildInfo": {}
                                                               }]
                                                               """);
                }

                if (path.Contains("/versions/1.5.0", StringComparison.Ordinal) && !path.EndsWith("/download", StringComparison.Ordinal))
                {
                    return TestHttpMessageHandler.JsonResponse("""
                                                               {
                                                                   "projectSlug": "test-plugin",
                                                                   "buildId": 1,
                                                                   "manifestInfo": {
                                                                       "identifier": "OtherPlugin",
                                                                       "name": "Other Plugin",
                                                                       "version": "1.5.0"
                                                                   },
                                                                   "buildInfo": {}
                                                               }
                                                               """);
                }

                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }));
            httpClient.BaseAddress = new Uri("https://plugins.example/");
            var pluginDir = Path.Combine(Path.GetTempPath(), $"btcpay-plugin-test-{Guid.NewGuid():N}");
            try
            {
                var pluginService = new PluginService(
                    [],
                    new PluginBuilderClient(httpClient),
                    Options.Create(new DataDirectories { PluginDir = pluginDir }),
                    new PoliciesSettings(),
                    new BTCPayServerEnvironment(null, CreateNetworkProvider(ChainName.Regtest), null, new BTCPayServerOptions()));

                var ex = await Assert.ThrowsAsync<InvalidDataException>(() => pluginService.DownloadRemotePlugin("TestPlugin", "1.5.0"));

                Assert.Contains("does not match requested plugin", ex.Message);
            }
            finally
            {
                if (Directory.Exists(pluginDir))
                    Directory.Delete(pluginDir, true);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task DownloadPluginAndDependencies_LeavesPendingInstallIntactWhenDependenciesAreCyclic(bool dependencyInstalled)
        {
            using var httpClient = CreatePluginCatalogClient(
                MakeAvailablePlugin("PluginA", "1.0.0", ("pluginb", ">=1.0.0")),
                MakeAvailablePlugin("PluginB", "1.0.0", ("plugina", ">=1.0.0")));
            IBTCPayServerPlugin[] loaded = dependencyInstalled
                ? [MakeLoadedPlugin("PluginB", ("PluginA", ">=1.0.0"))]
                : [];
            var pluginDir = Path.Combine(Path.GetTempPath(), $"btcpay-plugin-cycle-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(pluginDir);
            try
            {
                var pendingArchive = Path.Combine(pluginDir, "PluginA.btcpay");
                byte[] originalContents = [0x00, 0x01];
                await File.WriteAllBytesAsync(pendingArchive, originalContents);
                PluginManager.QueueCommands(pluginDir, ("install", "PluginA"));
                var controller = CreatePluginManagerController(pluginDir, loaded, httpClient);

                var error = await controller.DownloadPluginAndDependencies("PluginA", null);

                Assert.Contains("cycl", error, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(("install", "PluginA"), Assert.Single(PluginManager.GetPendingCommands(pluginDir)));
                Assert.Equal(originalContents, await File.ReadAllBytesAsync(pendingArchive));
                Assert.False(File.Exists(Path.Combine(pluginDir, "PluginB.btcpay")));
            }
            finally
            {
                Directory.Delete(pluginDir, true);
            }
        }

        [Fact]
        public async Task DownloadPluginAndDependencies_SchedulesSharedDependencyOnlyOnce()
        {
            using var httpClient = CreatePluginCatalogClient(
                MakeAvailablePlugin("PluginA", "1.0.0", ("PluginB", ">=1.0.0"), ("PluginC", ">=1.0.0")),
                MakeAvailablePlugin("PluginB", "1.0.0", ("plugind", ">=1.0.0")),
                MakeAvailablePlugin("PluginC", "1.0.0", ("PluginD", ">=1.0.0")),
                MakeAvailablePlugin("PluginD", "1.0.0"));
            var pluginDir = Path.Combine(Path.GetTempPath(), $"btcpay-plugin-dependencies-test-{Guid.NewGuid():N}");
            try
            {
                var controller = CreatePluginManagerController(pluginDir, [], httpClient);

                var error = await controller.DownloadPluginAndDependencies("PluginA", null);

                Assert.Null(error);
                Assert.Equal(
                    new[] { "PluginD", "PluginB", "PluginC", "PluginA" },
                    PluginManager.GetPendingCommands(pluginDir).Select(command => command.plugin));
                Assert.True(File.Exists(Path.Combine(pluginDir, "PluginD.btcpay")));
            }
            finally
            {
                if (Directory.Exists(pluginDir))
                    Directory.Delete(pluginDir, true);
            }
        }

        private static HttpClient CreatePluginCatalogClient(params PluginService.AvailablePlugin[] plugins)
        {
            var catalog = plugins.ToDictionary(plugin => plugin.Identifier, StringComparer.OrdinalIgnoreCase);
            return new HttpClient(new TestHttpMessageHandler(request =>
            {
                var path = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath);
                var identifier = path.Split('/')[4].Trim('[', ']');
                if (!catalog.TryGetValue(identifier, out var plugin))
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
                if (path.EndsWith("/download", StringComparison.Ordinal))
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([0x50, 0x4b]) };

                var manifest = JsonConvert.SerializeObject(new
                {
                    projectSlug = plugin.CatalogSlug,
                    buildId = 1,
                    manifestInfo = plugin,
                    buildInfo = new { }
                });
                return TestHttpMessageHandler.JsonResponse(
                    path.Contains("/versions/", StringComparison.Ordinal) ? manifest : $"[{manifest}]");
            })) { BaseAddress = new Uri("https://plugins.example/") };
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        public async Task SelectedPluginPanel_ReturnsBadRequestWhenSlugIsMissing(string slug)
        {
            using var httpClient = new HttpClient(new TestHttpMessageHandler(_ =>
                TestHttpMessageHandler.JsonResponse("[]")))
            {
                BaseAddress = new Uri("https://plugins.example/")
            };
            var controller = CreatePluginManagerController(Path.GetTempPath(), [], httpClient);

            var result = await controller.SelectedPluginPanel(slug);

            Assert.IsType<Microsoft.AspNetCore.Mvc.BadRequestResult>(result);
        }

        [Fact]
        public async Task SelectedPluginPanel_ReturnsServiceUnavailableWhenDirectoryLookupFails()
        {
            using var httpClient = new HttpClient(new TestHttpMessageHandler(_ =>
                new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)))
            {
                BaseAddress = new Uri("https://plugins.example/")
            };
            var controller = CreatePluginManagerController(Path.GetTempPath(), [], httpClient);

            var result = await controller.SelectedPluginPanel("testplugin");

            var statusCode = Assert.IsType<Microsoft.AspNetCore.Mvc.StatusCodeResult>(result);
            Assert.Equal((int)HttpStatusCode.ServiceUnavailable, statusCode.StatusCode);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task SelectedPluginPanel_LooksUpDirectoryPluginBySlug(bool includePreRelease)
        {
            var pluginDir = Path.Combine(Path.GetTempPath(), $"btcpay-plugin-directory-selection-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(pluginDir);
            Uri requestedUri = null;
            using var httpClient = new HttpClient(new TestHttpMessageHandler(request =>
            {
                requestedUri = request.RequestUri;
                return CreatePublishedVersionResponse("barebitcoin", "BTCPayServer.Plugins.BareBitcoin", "Bare Bitcoin", "2.0.1.0");
            }));
            httpClient.BaseAddress = new Uri("https://plugins.example/");
            var controller = CreatePluginManagerController(
                pluginDir,
                [],
                httpClient,
                new PoliciesSettings { PluginPreReleases = includePreRelease });

            try
            {
                var result = await controller.SelectedPluginPanel("barebitcoin");

                var partial = Assert.IsType<Microsoft.AspNetCore.Mvc.PartialViewResult>(result);
                var model = Assert.IsType<PluginSelectedPanelViewModel>(partial.Model);
                Assert.Equal("barebitcoin", model.SelectedSlug);
                Assert.Equal("BTCPayServer.Plugins.BareBitcoin", model.PluginIdentifier);
                Assert.Equal("2.0.1.0", model.InstallVersion);
                Assert.NotNull(requestedUri);
                Assert.Equal("/api/v1/plugins/directory/barebitcoin", requestedUri.AbsolutePath);
                var query = QueryHelpers.ParseQuery(requestedUri.Query);
                Assert.Equal(
                    BTCPayServerEnvironment.GetInformationalVersion().TrimStart('v').Split('+')[0],
                    query["btcpayVersion"].ToString());
                Assert.Equal(includePreRelease, bool.Parse(query["includePreRelease"].ToString()));
            }
            finally
            {
                Directory.Delete(pluginDir, true);
            }
        }

        [Fact]
        public async Task PluginDirectory_LoadsSelectedPluginBySlug()
        {
            var pluginDir = Path.Combine(Path.GetTempPath(), $"btcpay-plugin-directory-deep-link-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(pluginDir);
            using var httpClient = new HttpClient(new TestHttpMessageHandler(_ =>
                CreatePublishedVersionResponse("barebitcoin", "BTCPayServer.Plugins.BareBitcoin", "Bare Bitcoin", "2.0.1.0")));
            httpClient.BaseAddress = new Uri("https://plugins.example/");
            var controller = CreatePluginManagerController(pluginDir, [], httpClient);

            try
            {
                var result = await controller.PluginDirectory("barebitcoin");

                var view = Assert.IsType<Microsoft.AspNetCore.Mvc.ViewResult>(result);
                var model = Assert.IsType<PluginDirectoryViewModel>(view.Model);
                Assert.Equal("barebitcoin", model.SelectedPluginPanel.SelectedSlug);
                Assert.Equal("BTCPayServer.Plugins.BareBitcoin", model.SelectedPluginPanel.PluginIdentifier);
            }
            finally
            {
                Directory.Delete(pluginDir, true);
            }
        }

        [Theory]
        [InlineData("exolix-malicious", "ExolixMalicious", "1.0.0")]
        [InlineData("exolix", null, "1.0.0")]
        [InlineData("exolix", "Exolix", null)]
        public async Task SelectedPluginPanel_ReturnsServiceUnavailableWhenDirectoryResponseIsInvalid(
            string responseSlug,
            string responseIdentifier,
            string responseVersion)
        {
            using var httpClient = new HttpClient(new TestHttpMessageHandler(_ =>
                CreatePublishedVersionResponse(responseSlug, responseIdentifier, "Exolix", responseVersion)));
            httpClient.BaseAddress = new Uri("https://plugins.example/");
            var controller = CreatePluginManagerController(Path.GetTempPath(), [], httpClient);

            var result = await controller.SelectedPluginPanel("exolix");

            var statusCode = Assert.IsType<Microsoft.AspNetCore.Mvc.StatusCodeResult>(result);
            Assert.Equal((int)HttpStatusCode.ServiceUnavailable, statusCode.StatusCode);
        }

        [Fact]
        public void PluginDirectoryViewModel_HidesInstalledAndDisabledIdentifiersForEmbed()
        {
            var model = CreatePluginDirectoryViewModel(
                disabled: new Dictionary<string, Version> { { "DisabledPlugin", new Version(1, 0, 0) } },
                loadedPlugins: [MakeLoadedPlugin("InstalledPlugin")]);

            Assert.Equal(["DisabledPlugin", "InstalledPlugin"], model.HiddenPluginIdentifiers);
        }

        [Fact]
        public void PluginDirectoryViewModel_DoesNotAllowInstallForInstalledPlugin()
        {
            var model = CreatePluginDirectoryViewModel(
                loadedPlugins: [MakeLoadedPlugin("InstalledPlugin")],
                selectedPlugin: MakeAvailablePlugin("InstalledPlugin", "1.1.0"));

            Assert.Equal("InstalledPlugin", model.SelectedPluginPanel.PluginIdentifier);
            Assert.Equal("installedplugin", model.SelectedPluginPanel.SelectedSlug);
            Assert.Null(model.SelectedPluginPanel.InstallVersion);
        }

        [Fact]
        public void PluginDirectoryViewModel_DoesNotAllowInstallForDisabledPlugin()
        {
            var model = CreatePluginDirectoryViewModel(
                disabled: new Dictionary<string, Version> { { "DisabledPlugin", new Version(1, 0, 0) } },
                selectedPlugin: MakeAvailablePlugin("DisabledPlugin", "1.1.0"));

            Assert.Equal("DisabledPlugin", model.SelectedPluginPanel.PluginIdentifier);
            Assert.Null(model.SelectedPluginPanel.InstallVersion);
        }

        [Fact]
        public void PluginDirectoryViewModel_ExposesPendingAction()
        {
            var pendingManifest = MakeAvailablePlugin("TestPlugin", "0.9.0");
            var model = CreatePluginDirectoryViewModel(
                selectedPlugin: MakeAvailablePlugin("TestPlugin", "1.0.0"),
                command: ("install", "TestPlugin"),
                pendingManifest: pendingManifest);

            Assert.True(model.HasPendingActions);
            Assert.Equal("install", model.SelectedPluginPanel.PendingAction);
            Assert.Null(model.SelectedPluginPanel.InstallVersion);
            Assert.Equal(new Version(0, 9, 0), model.SelectedPluginPanel.PendingVersion);
        }

        [Fact]
        public void PluginService_LoadsPendingInstallAndEnableManifests()
        {
            var pluginDir = Path.Combine(Path.GetTempPath(), $"btcpay-plugin-manifest-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(pluginDir);
            try
            {
                var installManifest = MakeAvailablePlugin("InstallPlugin", "1.2.0", ("InstallDependency", ">=1.0.0"));
                File.WriteAllText(
                    Path.Combine(pluginDir, "InstallPlugin.json"),
                    JsonConvert.SerializeObject(installManifest));

                var enablePluginDir = Path.Combine(pluginDir, "EnablePlugin");
                Directory.CreateDirectory(enablePluginDir);
                var enableManifest = MakeAvailablePlugin("EnablePlugin", "2.3.0", ("EnableDependency", ">=2.0.0"));
                File.WriteAllText(
                    Path.Combine(enablePluginDir, "EnablePlugin.json"),
                    JsonConvert.SerializeObject(enableManifest));

                using var httpClient = new HttpClient { BaseAddress = new Uri("https://plugins.example/") };
                var pluginService = new PluginService(
                    [],
                    new PluginBuilderClient(httpClient),
                    Options.Create(new DataDirectories { PluginDir = pluginDir }),
                    new PoliciesSettings(),
                    new BTCPayServerEnvironment(null, CreateNetworkProvider(ChainName.Regtest), null, new BTCPayServerOptions()));

                var pendingInstall = pluginService.GetPendingPluginManifest("install", "InstallPlugin");
                Assert.Equal(new Version(1, 2, 0), pendingInstall.Version);
                Assert.Equal("InstallDependency", Assert.Single(pendingInstall.Dependencies).Identifier);

                var pendingEnable = pluginService.GetPendingPluginManifest("enable", "EnablePlugin");
                Assert.Equal(new Version(2, 3, 0), pendingEnable.Version);
                Assert.Equal("EnableDependency", Assert.Single(pendingEnable.Dependencies).Identifier);
            }
            finally
            {
                Directory.Delete(pluginDir, true);
            }
        }

        [Fact]
        public async Task InstalledPluginsViewModel_IncludesPendingInstallationWithoutLocalPlugin()
        {
            var pendingManifest = MakeAvailablePlugin("PendingPlugin", "1.2.0");
            pendingManifest.Name = "Pending Plugin";
            var remotePlugin = MakeAvailablePlugin("pendingplugin", "2.0.0");
            remotePlugin.Name = "Remote name must not replace the pending manifest name";

            var model = await CreateInstalledPluginsViewModel(
                allAvailable: [remotePlugin],
                command: ("install", "PendingPlugin"),
                pendingManifest: pendingManifest);

            var plugin = Assert.Single(model.Plugins);
            Assert.Equal("PendingPlugin", plugin.Identifier);
            Assert.Equal("Pending Plugin", plugin.Name);
            Assert.Null(plugin.InstalledVersion);
            Assert.Equal(new Version(1, 2, 0), plugin.PendingVersion);
            Assert.False(plugin.IsActive);
            Assert.False(plugin.IsDisabled);
            Assert.Equal(PluginPendingAction.Install, plugin.PendingAction);
        }

        [Theory]
        [InlineData("install", true, false, PluginPendingAction.Update)]
        [InlineData("install", false, true, PluginPendingAction.UpdateAndEnable)]
        [InlineData("enable", false, true, PluginPendingAction.Enable)]
        [InlineData("disable", true, false, PluginPendingAction.Disable)]
        [InlineData("delete", true, false, PluginPendingAction.Uninstall)]
        [InlineData("repair", true, false, PluginPendingAction.Change)]
        public async Task InstalledPluginsViewModel_MapsPendingCommandsToSemanticActions(
            string command,
            bool isActive,
            bool isDisabled,
            PluginPendingAction expectedAction)
        {
            var model = await CreateInstalledPluginsViewModel(
                disabled: isDisabled
                    ? new Dictionary<string, Version> { ["TestPlugin"] = new(1, 0, 0) }
                    : null,
                loadedPlugins: isActive ? [MakeLoadedPlugin("TestPlugin")] : [],
                command: (command, "testplugin"),
                pendingManifest: command is "install" or "enable"
                    ? MakeAvailablePlugin("TestPlugin", "1.1.0")
                    : null);

            var plugin = Assert.Single(model.Plugins);
            Assert.Equal(expectedAction, plugin.PendingAction);
            Assert.Equal(isActive, plugin.IsActive);
            Assert.Equal(isDisabled, plugin.IsDisabled);
        }

        [Fact]
        public async Task InstalledPluginsViewModel_UsesLastPendingCommand()
        {
            var pluginDir = Path.Combine(Path.GetTempPath(), $"btcpay-plugin-last-command-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(pluginDir);
            try
            {
                PluginManager.QueueCommands(
                    pluginDir,
                    ("disable", "TESTPLUGIN"),
                    ("install", "testplugin"));
                File.WriteAllText(
                    Path.Combine(pluginDir, "testplugin.json"),
                    JsonConvert.SerializeObject(MakeAvailablePlugin("TestPlugin", "1.1.0")));
                using var httpClient = new HttpClient { BaseAddress = new Uri("https://plugins.example/") };
                var controller = CreatePluginManagerController(
                    pluginDir,
                    [MakeLoadedPlugin("TestPlugin")],
                    httpClient);

                var model = await controller.CreateInstalledPluginsViewModel([]);

                var plugin = Assert.Single(model.Plugins);
                Assert.Equal(PluginPendingAction.Update, plugin.PendingAction);
                Assert.Equal(new Version(1, 1, 0), plugin.PendingVersion);
            }
            finally
            {
                Directory.Delete(pluginDir, true);
            }
        }

        [Fact]
        public void PluginService_CancelCommandsRemovesEveryCommandForPlugin()
        {
            var pluginDir = Path.Combine(Path.GetTempPath(), $"btcpay-plugin-cancel-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(pluginDir);
            try
            {
                PluginManager.QueueCommands(
                    pluginDir,
                    ("install", "testplugin"),
                    ("enable", "OtherPlugin"),
                    ("delete", "TESTPLUGIN"));
                var stagedPlugin = Path.Combine(pluginDir, "testplugin" + PluginManager.BTCPayPluginSuffix);
                var stagedManifest = Path.Combine(pluginDir, "testplugin.json");
                File.WriteAllText(stagedPlugin, string.Empty);
                File.WriteAllText(stagedManifest, string.Empty);
                using var httpClient = new HttpClient { BaseAddress = new Uri("https://plugins.example/") };
                var pluginService = CreatePluginService(pluginDir, [], httpClient);

                pluginService.CancelCommands("TestPlugin");

                var remainingCommand = Assert.Single(pluginService.GetPendingCommands());
                Assert.Equal("enable", remainingCommand.command);
                Assert.Equal("OtherPlugin", remainingCommand.plugin);
                Assert.False(File.Exists(stagedPlugin));
                Assert.False(File.Exists(stagedManifest));
            }
            finally
            {
                Directory.Delete(pluginDir, true);
            }
        }

        [Theory]
        [InlineData("install")]
        [InlineData("enable")]
        public async Task InstalledPluginsViewModel_BlocksUninstallWhenPendingPluginHasNoManifest(string command)
        {
            InstalledPluginRequest[] requestedPlugins = null;
            using var httpClient = new HttpClient(new TestHttpMessageHandler(request =>
            {
                requestedPlugins = JsonConvert.DeserializeObject<InstalledPluginRequest[]>(
                    request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                return TestHttpMessageHandler.JsonResponse("""
                                                           [{
                                                               "projectSlug": "dependent",
                                                               "buildId": 1,
                                                               "manifestInfo": {
                                                                   "identifier": "Dependent",
                                                                   "name": "Dependent",
                                                                   "version": "1.0.0",
                                                                   "dependencies": [{
                                                                       "identifier": "Dependency",
                                                                       "condition": ">=1.0.0"
                                                                   }]
                                                               },
                                                               "buildInfo": {}
                                                           }]
                                                           """);
            }));
            httpClient.BaseAddress = new Uri("https://plugins.example/");
            var pluginDir = Path.Combine(Path.GetTempPath(), $"btcpay-plugin-pending-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(pluginDir);
            try
            {
                var disabled = command == "enable"
                    ? new Dictionary<string, Version> { ["Dependent"] = null }
                    : null;
                WritePluginState(pluginDir, disabled, (command, "Dependent"), null);
                var controller = CreatePluginManagerController(
                    pluginDir,
                    [MakeLoadedPlugin("Dependency")],
                    httpClient);

                var model = await controller.CreateInstalledPluginsViewModel();

                Assert.NotNull(requestedPlugins);
                Assert.Equal(2, requestedPlugins.Length);
                Assert.Contains(requestedPlugins,
                    plugin => plugin.Identifier == "Dependency" && plugin.Version == "1.0.0");
                Assert.Contains(requestedPlugins,
                    plugin => plugin.Identifier == "Dependent" && plugin.Version == "0.0.0");
                var dependency = Assert.Single(model.Plugins,
                    plugin => plugin.Identifier == "Dependency");
                Assert.False(dependency.CanUninstall);
            }
            finally
            {
                Directory.Delete(pluginDir, true);
            }
        }

        [Fact]
        public async Task InstalledPluginsViewModel_UsesPendingInstallManifestForUninstallProtection()
        {
            var pendingManifest = MakeAvailablePlugin("Dependent", "1.0.0", ("Dependency", ">=1.0.0"));
            var model = await CreateInstalledPluginsViewModel(
                loadedPlugins: [MakeLoadedPlugin("Dependency")],
                allAvailable: [MakeAvailablePlugin("Dependent", "2.0.0")],
                command: ("install", "Dependent"),
                pendingManifest: pendingManifest);

            var dependency = Assert.Single(model.Plugins,
                plugin => plugin.Identifier == "Dependency");
            Assert.False(dependency.CanUninstall);
        }

        [Fact]
        public async Task InstalledPluginsViewModel_UsesPendingEnableManifestInsteadOfLatestRemote()
        {
            var pendingManifest = MakeAvailablePlugin("Dependent", "1.0.0");
            var model = await CreateInstalledPluginsViewModel(
                disabled: new Dictionary<string, Version> { ["Dependent"] = new(1, 0, 0) },
                loadedPlugins: [MakeLoadedPlugin("Dependency")],
                allAvailable: [MakeAvailablePlugin("Dependent", "2.0.0", ("Dependency", ">=1.0.0"))],
                command: ("enable", "Dependent"),
                pendingManifest: pendingManifest);

            var dependency = Assert.Single(model.Plugins,
                plugin => plugin.Identifier == "Dependency");
            Assert.True(dependency.CanUninstall);
        }

        [Fact]
        public async Task InstalledPluginsViewModel_DoesNotBlockUninstallWhenDependentPluginIsPendingDelete()
        {
            var model = await CreateInstalledPluginsViewModel(
                loadedPlugins: [
                    MakeLoadedPlugin("Dependency"),
                    MakeLoadedPlugin("Dependent", ("Dependency", ">=1.0.0"))
                ],
                command: ("delete", "Dependent"));

            var dependency = Assert.Single(model.Plugins,
                plugin => plugin.Identifier == "Dependency");
            Assert.True(dependency.CanUninstall);
        }

        [Fact]
        public void PluginDirectoryIframeUrl_IncludesCompatibilityQuery()
        {
            var url = UIPluginManagerController.BuildDirectoryIframeUrl(
                new Uri("https://plugins.example.com/catalog?tenant=one#section"),
                "2.3.7",
                true);

            Assert.Equal(
                "https://plugins.example.com/catalog/public/plugins?embed=1&btcpayVersion=2.3.7&includePreRelease=true",
                url);
        }

        [Fact]
        public async Task PluginBuilderClientConfiguration_PreservesPluginSourceSubpath()
        {
            Uri requestedUri = null;
            HttpMethod requestedMethod = null;
            using var httpClient = new HttpClient(new TestHttpMessageHandler(request =>
            {
                requestedUri = request.RequestUri;
                requestedMethod = request.Method;
                return TestHttpMessageHandler.JsonResponse("[]");
            }));
            PluginManagerPlugin.ConfigurePluginBuilderClient(
                new PoliciesSettings { PluginSource = "https://plugins.example.com/catalog?tenant=one#section" },
                httpClient);

            await new PluginBuilderClient(httpClient).GetInstalledPluginsUpdates(
                "2.3.7",
                false,
                [new InstalledPluginRequest("TestPlugin", "1.0.0")]);

            Assert.Equal("https://plugins.example.com/catalog/", httpClient.BaseAddress.AbsoluteUri);
            Assert.Equal(HttpMethod.Post, requestedMethod);
            Assert.Equal("/catalog/api/v1/plugins/updates", requestedUri.AbsolutePath);
            Assert.Contains("btcpayVersion=2.3.7", requestedUri.Query);
            Assert.False(bool.Parse(QueryHelpers.ParseQuery(requestedUri.Query)["includePreRelease"].ToString()));
            Assert.DoesNotContain("tenant=one", requestedUri.Query);
            Assert.Empty(requestedUri.Fragment);
        }

        [Fact]
        public async Task LatestVersionsForInstalledPlugins_RequestsOnlyEligibleInstalledPlugins()
        {
            var systemPlugin = MakeLoadedPlugin("SystemPlugin");
            systemPlugin.SystemPlugin = true;
            var requestCount = 0;
            Uri requestedUri = null;
            HttpMethod requestedMethod = null;
            InstalledPluginRequest[] requestedPlugins = null;
            using var httpClient = new HttpClient(new TestHttpMessageHandler(request =>
            {
                requestCount++;
                requestedUri = request.RequestUri;
                requestedMethod = request.Method;
                requestedPlugins = JsonConvert.DeserializeObject<InstalledPluginRequest[]>(
                    request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                return TestHttpMessageHandler.JsonResponse("""
                                                           [{
                                                               "projectSlug": "loaded-plugin",
                                                               "buildId": 1,
                                                               "changelog": "Fix invoice links.\nImprove setup.",
                                                               "manifestInfo": {
                                                                   "identifier": "loadedplugin",
                                                                   "name": "Loaded Plugin",
                                                                   "version": "1.1.0"
                                                               }
                                                           }]
                                                           """);
            }))
            {
                BaseAddress = new Uri("https://plugins.example/")
            };
            var pluginService = CreatePluginService(
                Path.GetTempPath(),
                [MakeLoadedPlugin("LoadedPlugin"), systemPlugin],
                httpClient,
                new PoliciesSettings { PluginPreReleases = true });

            var updates = await pluginService.GetLatestVersionsForInstalledPlugins(
                new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase)
                {
                    ["loadedplugin"] = new Version(0, 9, 0),
                    ["DisabledPlugin"] = new Version(2, 0, 0),
                    ["UnknownVersionPlugin"] = null
                });

            Assert.Equal(1, requestCount);
            Assert.NotNull(requestedUri);
            Assert.Equal(HttpMethod.Post, requestedMethod);
            Assert.Equal("/api/v1/plugins/updates", requestedUri.AbsolutePath);
            var query = QueryHelpers.ParseQuery(requestedUri.Query);
            Assert.Equal(
                BTCPayServerEnvironment.GetInformationalVersion().TrimStart('v').Split('+')[0],
                query["btcpayVersion"].ToString());
            Assert.True(bool.Parse(query["includePreRelease"].ToString()));
            Assert.NotNull(requestedPlugins);
            Assert.Equal(2, requestedPlugins.Length);
            Assert.Single(requestedPlugins, plugin => plugin.Identifier == "LoadedPlugin" && plugin.Version == "1.0.0");
            Assert.Single(requestedPlugins, plugin => plugin.Identifier == "DisabledPlugin" && plugin.Version == "2.0.0");
            Assert.DoesNotContain(requestedPlugins, plugin => plugin.Identifier == "SystemPlugin");
            Assert.DoesNotContain(requestedPlugins, plugin => plugin.Identifier == "UnknownVersionPlugin");

            var update = Assert.Single(updates);
            Assert.Equal("loadedplugin", update.Identifier);
            Assert.Equal(new Version(1, 1, 0), update.Version);
            Assert.Equal("Fix invoice links.\nImprove setup.", update.ReleaseNotes);
        }

        [Fact]
        public async Task LatestVersionsForInstalledPlugins_DoesNotCallBuilderWhenNoEligiblePlugins()
        {
            var systemPlugin = MakeLoadedPlugin("SystemPlugin");
            systemPlugin.SystemPlugin = true;
            using var httpClient = new HttpClient(new TestHttpMessageHandler(_ =>
                throw new InvalidOperationException("The plugin builder should not be called.")))
            {
                BaseAddress = new Uri("https://plugins.example/")
            };
            var pluginService = CreatePluginService(Path.GetTempPath(), [systemPlugin], httpClient);

            var updates = await pluginService.GetLatestVersionsForInstalledPlugins(
                new Dictionary<string, Version> { ["UnknownVersionPlugin"] = null });

            Assert.Empty(updates);
        }

        [Fact]
        public async Task LatestVersionsForInstalledPlugins_PropagatesCancellation()
        {
            var handler = new BlockingHttpMessageHandler();
            using var httpClient = new HttpClient(handler);
            httpClient.BaseAddress = new Uri("https://plugins.example/");
            var pluginService = CreatePluginService(
                Path.GetTempPath(),
                [MakeLoadedPlugin("TestPlugin")],
                httpClient);
            using var cancellationTokenSource = new CancellationTokenSource();

            var lookupTask = pluginService.GetLatestVersionsForInstalledPlugins(
                new Dictionary<string, Version>(),
                cancellationToken: cancellationTokenSource.Token);
            await handler.RequestStarted.Task.WaitAsync(TimeSpan.FromSeconds(1), cancellationTokenSource.Token);
            await cancellationTokenSource.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                lookupTask.WaitAsync(TimeSpan.FromSeconds(1)));
        }

        private static PluginService.AvailablePlugin MakeAvailablePlugin(
            string identifier, string version, params (string id, string condition)[] dependencies)
        {
            return new PluginService.AvailablePlugin
            {
                Identifier = identifier,
                CatalogSlug = identifier.ToLowerInvariant(),
                Name = identifier,
                Version = Version.Parse(version),
                Dependencies = dependencies.Select(d => new IBTCPayServerPlugin.PluginDependency
                {
                    Identifier = d.id,
                    Condition = d.condition
                }).ToArray()
            };
        }

        private static HttpResponseMessage CreatePublishedVersionResponse(
            string slug,
            string identifier,
            string name,
            string version)
        {
            var body = JsonConvert.SerializeObject(new
            {
                projectSlug = slug,
                buildId = 1,
                manifestInfo = new
                {
                    identifier,
                    name,
                    version
                },
                buildInfo = new { }
            });
            return TestHttpMessageHandler.JsonResponse(body);
        }

        private static IBTCPayServerPlugin MakeLoadedPlugin(
            string identifier,
            params (string id, string condition)[] dependencies)
        {
            return new TestPlugin(
                identifier,
                dependencies.Select(d => new IBTCPayServerPlugin.PluginDependency
                {
                    Identifier = d.id,
                    Condition = d.condition
                }).ToArray());
        }

        private static IBTCPayServerPlugin MakeNamedLoadedPlugin(string identifier, string name)
        {
            return new TestPlugin(identifier, [], name);
        }

        private async Task<InstalledPluginsViewModel> CreateInstalledPluginsViewModel(
            Dictionary<string, Version> disabled = null,
            IEnumerable<PluginService.AvailablePlugin> allAvailable = null,
            IEnumerable<IBTCPayServerPlugin> loadedPlugins = null,
            (string action, string plugin)? command = null,
            PluginService.AvailablePlugin pendingManifest = null)
        {
            var loaded = loadedPlugins?.ToArray() ?? [];
            var pluginDir = Path.Combine(Path.GetTempPath(), $"btcpay-plugin-projection-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(pluginDir);
            try
            {
                WritePluginState(pluginDir, disabled, command, pendingManifest);
                using var httpClient = new HttpClient { BaseAddress = new Uri("https://plugins.example/builder") };
                var controller = CreatePluginManagerController(pluginDir, loaded, httpClient);
                return await controller.CreateInstalledPluginsViewModel(allAvailable ?? []);
            }
            finally
            {
                Directory.Delete(pluginDir, true);
            }
        }

        private PluginDirectoryViewModel CreatePluginDirectoryViewModel(
            Dictionary<string, Version> disabled = null,
            PluginService.AvailablePlugin selectedPlugin = null,
            IEnumerable<IBTCPayServerPlugin> loadedPlugins = null,
            (string action, string plugin)? command = null,
            PluginService.AvailablePlugin pendingManifest = null)
        {
            var loaded = loadedPlugins?.ToArray() ?? [];
            var pluginDir = Path.Combine(Path.GetTempPath(), $"btcpay-plugin-directory-projection-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(pluginDir);
            try
            {
                WritePluginState(pluginDir, disabled, command, pendingManifest);
                using var httpClient = new HttpClient { BaseAddress = new Uri("https://plugins.example/") };
                var controller = CreatePluginManagerController(pluginDir, loaded, httpClient);
                return controller.CreatePluginDirectoryViewModel(selectedPlugin);
            }
            finally
            {
                Directory.Delete(pluginDir, true);
            }
        }

        private UIPluginManagerController CreatePluginManagerController(
            string pluginDir,
            IEnumerable<IBTCPayServerPlugin> loadedPlugins,
            HttpClient httpClient,
            PoliciesSettings policiesSettings = null)
        {
            policiesSettings ??= new PoliciesSettings();
            var pluginService = CreatePluginService(
                pluginDir,
                loadedPlugins,
                httpClient,
                policiesSettings);
            return new UIPluginManagerController(pluginService, policiesSettings, null);
        }

        private PluginService CreatePluginService(
            string pluginDir,
            IEnumerable<IBTCPayServerPlugin> loadedPlugins,
            HttpClient httpClient,
            PoliciesSettings policiesSettings = null)
        {
            policiesSettings ??= new PoliciesSettings();
            return new PluginService(
                loadedPlugins,
                new PluginBuilderClient(httpClient),
                Options.Create(new DataDirectories { PluginDir = pluginDir }),
                policiesSettings,
                new BTCPayServerEnvironment(null, CreateNetworkProvider(ChainName.Regtest), null, new BTCPayServerOptions()));
        }

        private static void WritePluginState(
            string pluginDir,
            Dictionary<string, Version> disabled,
            (string action, string plugin)? command,
            PluginService.AvailablePlugin pendingManifest)
        {
            if (disabled is { Count: > 0 })
            {
                File.WriteAllLines(Path.Combine(pluginDir, "disabled"), disabled.Keys);
                foreach (var (identifier, version) in disabled)
                {
                    var disabledPluginDir = Path.Combine(pluginDir, identifier);
                    Directory.CreateDirectory(disabledPluginDir);
                    if (version is null)
                        continue;

                    var manifest = MakeAvailablePlugin(identifier, version.ToString());
                    File.WriteAllText(
                        Path.Combine(disabledPluginDir, identifier + ".json"),
                        JsonConvert.SerializeObject(manifest));
                }
            }

            if (command is not { } pendingCommand)
                return;

            var (action, plugin) = pendingCommand;
            File.WriteAllText(Path.Combine(pluginDir, "commands"), $"{action}:{plugin}");
            var manifestPath = action switch
            {
                "install" => Path.Combine(pluginDir, plugin + ".json"),
                "enable" => Path.Combine(pluginDir, plugin, plugin + ".json"),
                _ => null
            };
            if (pendingManifest is null || manifestPath is null)
                return;

            Directory.CreateDirectory(Path.GetDirectoryName(manifestPath)!);
            File.WriteAllText(manifestPath, JsonConvert.SerializeObject(pendingManifest));
        }

        private sealed class BlockingHttpMessageHandler : HttpMessageHandler
        {
            public TaskCompletionSource<bool> RequestStarted { get; } = new(
                TaskCreationOptions.RunContinuationsAsynchronously);

            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestStarted.TrySetResult(true);
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                throw new InvalidOperationException("The request should have been cancelled.");
            }
        }

        private sealed class TestPlugin(
            string identifier,
            IBTCPayServerPlugin.PluginDependency[] dependencies,
            string name = null) : BaseBTCPayServerPlugin
        {
            public override string Identifier => identifier;
            public override string Name => name ?? identifier;
            public override Version Version => new(1, 0, 0);
            public override string Description => identifier;
            public override IBTCPayServerPlugin.PluginDependency[] Dependencies => dependencies;
        }
    }
}
