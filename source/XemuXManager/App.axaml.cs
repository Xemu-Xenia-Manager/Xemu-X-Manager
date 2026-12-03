using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using XemuXManager.Services;
using XemuXManager.Logging;
using XemuXManager.ViewModels.Pages;
using XemuXManager.Xemu;
using XemuXManager.Views.Shell;

namespace XemuXManager;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    public static Window? MainWindow { get; private set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            InitializeServices();
            MainWindow window = new MainWindow();
            InitializeForHostedWindow(window);
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }

    public static void InitializeForHostedWindow(Window window)
    {
        InitializeServices();
        MainWindow = window;
    }

    public static void InitializeServices()
    {
        if (Services == null)
        {
            ServiceCollection services = new ServiceCollection();
            services.AddXemuServices();
            services.AddSingleton<XemuWindowLayoutSettings>();
            services.AddSingleton<XemuDashboardPageViewModel>();
            services.AddSingleton<XemuSettingsPageViewModel>();
            services.AddSingleton<XemuLibraryPageViewModel>();
            services.AddSingleton<NavigationService>();
            Services = services.BuildServiceProvider();
            _ = Services.GetRequiredService<XemuThemeService>();
        }
    }
}