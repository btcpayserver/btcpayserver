#nullable enable
using System;
using Newtonsoft.Json;

namespace BTCPayServer.Client.Models;

public class PluginManagementData
{
    public PluginData[] Plugins { get; set; } = Array.Empty<PluginData>();
    public bool RestartRequired { get; set; }
}

public class PluginData
{
    public string Identifier { get; set; } = "";
    public string? Name { get; set; }
    public bool Loaded { get; set; }
    public bool Present { get; set; }
    public bool Staged { get; set; }
    public bool Disabled { get; set; }
    public string? Version { get; set; }
    public string? LoadedVersion { get; set; }
    public string? StagedVersion { get; set; }
    public PluginDependencyData[]? Dependencies { get; set; }
    public string[] PendingActions { get; set; } = Array.Empty<string>();
    public PluginFailureData? Failure { get; set; }
}

public class PluginDependencyData
{
    public string Identifier { get; set; } = "";
    public string? Condition { get; set; }
}

public class PluginFailureData
{
    [JsonConverter(typeof(NBitcoin.JsonConverters.DateTimeToUnixTimeConverter))]
    public DateTimeOffset Timestamp { get; set; }
    public string? PluginVersion { get; set; }
    [JsonProperty("btcpayVersion")]
    public string BTCPayVersion { get; set; } = "";
    public string Phase { get; set; } = "";
    public string Attribution { get; set; } = "";
    public string Details { get; set; } = "";
}

public class InstallPluginRequest
{
    public string? Version { get; set; }
    public string? DownloadUrl { get; set; }
}
