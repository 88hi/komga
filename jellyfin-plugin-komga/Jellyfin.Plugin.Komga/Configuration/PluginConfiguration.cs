using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Komga.Configuration;

public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Whether to inject the Komga entry into Jellyfin Web sidebar.
    /// </summary>
    public bool InjectSidebarEntry { get; set; } = true;

    /// <summary>
    /// Label shown in Jellyfin Web sidebar.
    /// </summary>
    public string SidebarLabel { get; set; } = "漫画 / Komga";

    /// <summary>
    /// Automatically scan Jellyfin Books libraries when Jellyfin finishes scanning.
    /// </summary>
    public bool SyncOnJellyfinScan { get; set; } = true;

    /// <summary>
    /// Thumbnail max height in pixels.
    /// </summary>
    public int ThumbnailMaxHeight { get; set; } = 600;
}
