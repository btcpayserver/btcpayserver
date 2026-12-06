using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Constants;
using BTCPayServer.Abstractions.Contracts;
using BTCPayServer.Abstractions.Extensions;
using BTCPayServer.Client.Models;
using BTCPayServer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BTCPayServer.Controllers.Greenfield;

[Controller]
[Authorize(AuthenticationSchemes = AuthenticationSchemes.Cookie + "," + AuthenticationSchemes.Greenfield)]
public class GreenfieldMiscController(PermissionService permissionService) : ControllerBase
{
    [Route("misc/permissions")]
    public IActionResult Permissions()
    {
        var nodes = new Dictionary<string, PermissionMetadata>();
        foreach (var def in permissionService.Definitions.Values)
        {
            var m = new PermissionMetadata { PermissionName = def.Policy };
            m.SubPermissions = permissionService.PermissionNodesByPolicy[m.PermissionName]
                .EnumerateDescendants(false).Select(e => e.Definition.Policy)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(e => e, StringComparer.OrdinalIgnoreCase)
                .ToList();
            nodes.Add(def.Policy, m);
        }
        var metadata = nodes.Values.OrderBy(v => v.PermissionName, StringComparer.OrdinalIgnoreCase).ToArray();
        return new JsonResult(metadata, new JsonSerializerSettings { Formatting = Formatting.Indented });
    }

    [Route("swagger/v1/swagger.json")]
    public async Task<IActionResult> Swagger([FromServices] IEnumerable<ISwaggerProvider> swaggerProviders)
    {
        JObject json = new();
        var res = await Task.WhenAll(swaggerProviders.Select(provider => provider.Fetch()));
        foreach (var jObject in res)
        {
            if (json.ContainsKey("x-webhooks") && jObject.TryGetValue("x-webhooks", out var value))
            {
                (((JObject)json["x-webhooks"])!).Merge(value);
            }
            json.Merge(jObject);
        }
        var servers = new JArray();
        servers.Add(new JObject(new JProperty("url", HttpContext.Request.GetAbsoluteRoot())));
        json["servers"] = servers;

        if (json["tags"] is JArray tags)
        {
            json["tags"] = new JArray(tags
                .Select(o => (name: ((JObject)o)["name"].Value<string>(), o))
                .OrderBy(o => o.name)
                .Select(o => o.o)
                .ToArray<object>());
        }

        if (json["x-webhooks"] is JObject webhooks)
        {
            json["x-webhooks"] = new JObject(webhooks.Properties()
                .OrderBy(o => o.Name)
                .ToArray<object>());
        }

        return new JsonResult(json);
    }
}
