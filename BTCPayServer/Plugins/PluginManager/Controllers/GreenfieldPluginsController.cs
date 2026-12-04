#nullable enable
using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Constants;
using BTCPayServer.Abstractions.Extensions;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using BTCPayServer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace BTCPayServer.Plugins.PluginManagement.Controllers;

[ApiController]
[EnableCors(CorsPolicies.All)]
[Authorize(AuthenticationSchemes = AuthenticationSchemes.Greenfield)]
public class GreenfieldPluginsController(
    PluginManagementService plugins,
    IHostApplicationLifetime applicationLifetime,
    ILogger<GreenfieldPluginsController> logger) : ControllerBase
{
    [HttpGet("~/api/v1/server/plugins")]
    [Authorize(Policy = Policies.CanViewPlugins)]
    public Task<IActionResult> GetPlugins(CancellationToken cancellationToken) =>
        Execute(async () => await plugins.GetPlugins(cancellationToken), cancellationToken);

    [HttpGet("~/api/v1/server/plugins/{pluginId}")]
    [Authorize(Policy = Policies.CanViewPlugins)]
    public Task<IActionResult> GetPlugin(string pluginId, CancellationToken cancellationToken) =>
        Execute(async () => await plugins.GetPlugin(pluginId, cancellationToken), cancellationToken);

    [HttpPost("~/api/v1/server/plugins/{pluginId}/install")]
    [Authorize(Policy = Policies.CanManagePlugins)]
    public Task<IActionResult> InstallPlugin(string pluginId, [FromBody] InstallPluginRequest request, CancellationToken cancellationToken) =>
        Execute(async () => await plugins.Install(pluginId, request, cancellationToken), cancellationToken, "install", pluginId);

    [HttpPost("~/api/v1/server/plugins/{pluginId}/upload")]
    [Authorize(Policy = Policies.CanManagePlugins)]
    [RequestSizeLimit(PluginManagementService.MaxPackageSize + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = PluginManagementService.MaxPackageSize)]
    public async Task<IActionResult> UploadPlugin(string pluginId, IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            ModelState.AddModelError("file", "A non-empty .btcpay package is required.");
            return this.CreateValidationError(ModelState);
        }
        await using var stream = file.OpenReadStream();
        return await Execute(async () => await plugins.Upload(pluginId, file.FileName, stream, cancellationToken), cancellationToken, "upload", pluginId);
    }

    [HttpPost("~/api/v1/server/plugins/{pluginId}/enable")]
    [Authorize(Policy = Policies.CanManagePlugins)]
    public Task<IActionResult> EnablePlugin(string pluginId, CancellationToken cancellationToken) =>
        Change(pluginId, "enable", cancellationToken);

    [HttpPost("~/api/v1/server/plugins/{pluginId}/disable")]
    [Authorize(Policy = Policies.CanManagePlugins)]
    public Task<IActionResult> DisablePlugin(string pluginId, CancellationToken cancellationToken) =>
        Change(pluginId, "disable", cancellationToken);

    [HttpDelete("~/api/v1/server/plugins/{pluginId}")]
    [Authorize(Policy = Policies.CanManagePlugins)]
    public Task<IActionResult> UninstallPlugin(string pluginId, CancellationToken cancellationToken) =>
        Change(pluginId, "delete", cancellationToken);

    [HttpDelete("~/api/v1/server/plugins/{pluginId}/pending")]
    [Authorize(Policy = Policies.CanManagePlugins)]
    public Task<IActionResult> CancelPluginChanges(string pluginId, CancellationToken cancellationToken) =>
        Change(pluginId, "cancel", cancellationToken);

    private Task<IActionResult> Change(string pluginId, string action, CancellationToken cancellationToken) =>
        Execute(async () => await plugins.Change(pluginId, action, cancellationToken), cancellationToken, action, pluginId);

    [HttpPost("~/api/v1/server/restart")]
    [Authorize(Policy = Policies.CanManagePlugins)]
    public IActionResult RestartServer()
    {
        logger.LogInformation("Server restart requested by account {AccountId}", User.GetIdOrNull());
        // Match the existing soft restart: allow the response to leave before stopping.
        _ = Task.Delay(TimeSpan.FromSeconds(3)).ContinueWith(_ => applicationLifetime.StopApplication(), TaskScheduler.Default);
        return Ok();
    }

    private async Task<IActionResult> Execute(Func<Task<object>> operation, CancellationToken cancellationToken, string? action = null, string? identifier = null)
    {
        try
        {
            var result = await operation();
            if (action is not null)
                logger.LogInformation("Plugin action {Action} for {PluginId} requested by account {AccountId}",
                    action, identifier, User.GetIdOrNull());
            return Ok(result);
        }
        catch (PluginManagementException ex)
        {
            if (ex.ValidationPath is not null)
            {
                ModelState.AddModelError(ex.ValidationPath, ex.Message);
                return this.CreateValidationError(ModelState);
            }
            return this.CreateAPIError(ex.StatusCode, ex.Code, ex.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return this.CreateAPIError(503, "plugin-source-unavailable", "The plugin source timed out.");
        }
        catch (HttpRequestException)
        {
            return this.CreateAPIError(503, "plugin-source-unavailable", "The plugin source could not supply the requested package or metadata.");
        }
        catch (JsonException)
        {
            return this.CreateAPIError(503, "invalid-plugin-metadata", "The plugin metadata could not be read.");
        }
        catch (InvalidOperationException ex)
        {
            return this.CreateAPIError(400, "plugin-installation-failed", ex.Message);
        }
        catch (IOException ex)
        {
            logger.LogWarning(ex, "Plugin management storage or package operation failed");
            return this.CreateAPIError(503, "plugin-storage-unavailable", "Plugin files or metadata could not be read or written.");
        }
    }
}
