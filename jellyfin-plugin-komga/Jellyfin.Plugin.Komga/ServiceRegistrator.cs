using Jellyfin.Plugin.Komga.Auth;
using Jellyfin.Plugin.Komga.Data;
using Jellyfin.Plugin.Komga.Scanner;
using Jellyfin.Plugin.Komga.Services;
using Jellyfin.Plugin.Komga.Web;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.Komga;

public class ServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<KomgaDb>(_ =>
        {
            var dataPath = Plugin.Instance?.PluginDataPath
                ?? Path.Combine(AppContext.BaseDirectory, "komga-data");
            return new KomgaDb(dataPath);
        });

        serviceCollection.AddSingleton<KomgaSseService>();
        serviceCollection.AddScoped<KomgaAuthService>();
        serviceCollection.AddScoped<KomgaQueryService>();

        serviceCollection.AddSingleton<KomgaLibrarySyncService>();
        serviceCollection.AddHostedService(sp => sp.GetRequiredService<KomgaLibrarySyncService>());
        serviceCollection.AddSingleton<ILibraryPostScanTask>(sp => sp.GetRequiredService<KomgaLibrarySyncService>());

        serviceCollection.AddTransient<IStartupFilter, KomgaStartupFilter>();
    }
}
