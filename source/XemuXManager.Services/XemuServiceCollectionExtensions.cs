using Microsoft.Extensions.DependencyInjection;
using XemuXManager.Xemu;

namespace XemuXManager.Services;

public static class XemuServiceCollectionExtensions
{
    public static IServiceCollection AddXemuServices(this IServiceCollection services)
    {
        services.AddSingleton(new XemuBackend(
            XemuAppDataPaths.InstallDirectory,
            XemuAppDataPaths.PlaytimeFile));
        services.AddSingleton<XemuLibraryDisplaySettings>();
        services.AddSingleton<XemuSystemSettings>();
        services.AddSingleton<XemuThemeService>();
        services.AddSingleton<XemuManagerUpdateService>();
        return services;
    }
}