using System;
using System.Collections.Generic;

namespace BTCPayServer.Plugins.PluginManagement.Models
{
    public class InstalledPluginsViewModel
    {
        public List<InstalledPluginRowViewModel> Plugins { get; set; } = [];
    }

    public class InstalledPluginRowViewModel
    {
        public string Identifier { get; set; }
        public string PluginDetailsUrl { get; set; }
        public string Name { get; set; }
        public Version InstalledVersion { get; set; }
        public Version AvailableVersion { get; set; }
        public string UpdateReleaseNotes { get; set; }
        public Version PendingVersion { get; set; }
        public bool IsActive { get; set; }
        public bool IsDisabled { get; set; }
        public PluginFailureDiagnostic Failure { get; set; }
        public PluginPendingAction? PendingAction { get; set; }
        public bool UpdateDependenciesMet { get; set; }
        public bool CanUninstall { get; set; }
    }

    public enum PluginPendingAction
    {
        Install,
        Update,
        UpdateAndEnable,
        Enable,
        Disable,
        Uninstall,
        Change
    }

    public class PluginDirectoryViewModel
    {
        public string DirectoryIframeUrl { get; set; }
        public string[] HiddenPluginIdentifiers { get; set; } = [];
        public bool HasPendingActions { get; set; }
        public PluginSelectedPanelViewModel SelectedPluginPanel { get; set; } = new();
    }

    public class PluginSelectedPanelViewModel
    {
        public string SelectedSlug { get; set; }
        public string EmbeddedDetailsUrl { get; set; }
        public string PluginIdentifier { get; set; }
        public string PluginName { get; set; }
        public Version InstalledVersion { get; set; }
        public Version DisabledVersion { get; set; }
        public string PendingAction { get; set; }
        public Version PendingVersion { get; set; }
        public string InstallVersion { get; set; }
    }

}
