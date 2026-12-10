using System.Linq;
using System.Net;
using BTCPayServer.Client;
using BTCPayServer.Plugins.Maintenance.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AuthenticationSchemes = BTCPayServer.Abstractions.Constants.AuthenticationSchemes;

namespace BTCPayServer.Plugins.Maintenance.Controllers;

[Authorize(Policy = Policies.CanModifyServerSettings,
    AuthenticationSchemes = AuthenticationSchemes.Cookie)]
[Area(MaintenancePlugin.Area)]
public class UIMaintenanceController(
    HostIntegrationState hostIntegrationState) : Controller
{
    [HttpGet("server/maintenance")]
    public IActionResult Maintenance()
    {
        var hostIntegration = hostIntegrationState.Current;
        if (hostIntegration is null)
            return NotFound();

        var vm = new MaintenanceViewModel
        {
            SupportedCommands = (hostIntegration.Commands ?? []).ToHashSet(),
            DNSDomain = Request.Host.Host
        };

        if (IPAddress.TryParse(vm.DNSDomain, out var unused))
            vm.DNSDomain = null;

        return View("/Plugins/Maintenance/Views/Maintenance.cshtml", vm);
    }
}
