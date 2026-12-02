using System.Globalization;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using Jellyfin.Plugin.Komga.Configuration;

namespace Jellyfin.Plugin.Komga;

public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    public static Plugin? Instance { get; private set; }

    public override string Name => "Komga";

    public override Guid Id => Guid.Parse("8f4a7e3b-5c2d-4e9a-9f1b-6d2c3a4e5f01");

    public override string Description =>
        "原生 C# 漫画/杂志管理与在线阅读插件（复用 Jellyfin 账号、权限与 Books 媒体库，内置 Komga Next-UI 与原生阅读器）。";

    public string PluginDataPath
    {
        get
        {
            var dir = Path.Combine(ApplicationPaths.PluginConfigurationsPath, "Komga");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public IEnumerable<PluginPageInfo> GetPages()
    {
        return new[]
        {
            new PluginPageInfo
            {
                Name = "komgaconfig",
                DisplayName = "Komga 漫画设置",
                EmbeddedResourcePath = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}.Configuration.configPage.html",
                    GetType().Namespace),
            }
        };
    }
}
