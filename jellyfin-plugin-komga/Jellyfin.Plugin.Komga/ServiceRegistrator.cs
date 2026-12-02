using Jellyfin.Plugin.Komga.Auth;
using Jellyfin.Plugin.Komga.Data;
using Jellyfin.Plugin.Komga.Scanner;
using Jellyfin.Plugin.Komga.Services;
using Jellyfin.Plugin.Komga.Web;
using MediaBrowser.Common.Configuration;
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
        serviceCollection.AddSingleton<KomgaDb>(sp =>
        {
            var appPaths = sp.GetRequiredService<IApplicationPaths>();
            var dataPath = Path.Combine(appPaths.PluginConfigurationsPath, "Komga");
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
