using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Komga.Configuration;

public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Whether to inject the Komga entry into Jellyfin Web navigation.
    /// </summary>
    public bool InjectSidebarEntry { get; set; } = true;

    /// <summary>
    /// Label shown for the Komga entry in Jellyfin Web.
    /// </summary>
    public string SidebarLabel { get; set; } = "漫画 / Komga";

    /// <summary>
    /// Placement of the Komga entry: "right" (top-right navbar + user menu), "right-dock" (also shows right-edge rail), or "left".
    /// </summary>
    public string EntryPlacement { get; set; } = "right";

    /// <summary>
    /// Whether to automatically import Jellyfin "Books" libraries. Disabled by default so users manage libraries manually.
    /// </summary>
    public bool AutoSyncJellyfinBooks { get; set; } = false;

    /// <summary>
    /// Automatically scan Komga libraries when Jellyfin finishes scanning.
    /// </summary>
    public bool SyncOnJellyfinScan { get; set; } = true;

    /// <summary>
    /// Thumbnail max height in pixels.
    /// </summary>
    public int ThumbnailMaxHeight { get; set; } = 600;
}
