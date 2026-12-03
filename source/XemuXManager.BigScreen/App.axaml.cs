using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using XemuXManager.BigScreen.Views;

namespace XemuXManager.BigScreen;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            XemuXManager.App.InitializeServices();
            BigScreenWindow window = new BigScreenWindow
            {
                WindowState = WindowState.FullScreen
            };
            XemuXManager.App.InitializeForHostedWindow(window);
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}