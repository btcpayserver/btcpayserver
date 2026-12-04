using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Client.Models;

namespace BTCPayServer.Client;

public partial class BTCPayServerClient
{
    public virtual Task<PluginManagementData> GetPlugins(CancellationToken token = default) =>
        SendHttpRequest<PluginManagementData>($"api/v1/server/plugins", null, HttpMethod.Get, token);

    public virtual Task<PluginData> GetPlugin(string pluginId, CancellationToken token = default) =>
        SendHttpRequest<PluginData>($"api/v1/server/plugins/{pluginId}", null, HttpMethod.Get, token);

    public virtual Task<PluginManagementData> InstallPlugin(string pluginId, InstallPluginRequest request, CancellationToken token = default) =>
        SendHttpRequest<PluginManagementData>($"api/v1/server/plugins/{pluginId}/install", request, HttpMethod.Post, token);

    public virtual Task<PluginManagementData> UploadPlugin(string pluginId, string filePath, CancellationToken token = default) =>
        UploadFileRequest<PluginManagementData>($"api/v1/server/plugins/{pluginId}/upload", filePath, "application/octet-stream", "file", HttpMethod.Post, token);

    public virtual Task<PluginManagementData> EnablePlugin(string pluginId, CancellationToken token = default) =>
        SendHttpRequest<PluginManagementData>($"api/v1/server/plugins/{pluginId}/enable", null, HttpMethod.Post, token);

    public virtual Task<PluginManagementData> DisablePlugin(string pluginId, CancellationToken token = default) =>
        SendHttpRequest<PluginManagementData>($"api/v1/server/plugins/{pluginId}/disable", null, HttpMethod.Post, token);

    public virtual Task<PluginManagementData> UninstallPlugin(string pluginId, CancellationToken token = default) =>
        SendHttpRequest<PluginManagementData>($"api/v1/server/plugins/{pluginId}", null, HttpMethod.Delete, token);

    public virtual Task<PluginManagementData> CancelPluginChanges(string pluginId, CancellationToken token = default) =>
        SendHttpRequest<PluginManagementData>($"api/v1/server/plugins/{pluginId}/pending", null, HttpMethod.Delete, token);

    public virtual Task RestartServer(CancellationToken token = default) =>
        SendHttpRequest($"api/v1/server/restart", null, HttpMethod.Post, token);
}
