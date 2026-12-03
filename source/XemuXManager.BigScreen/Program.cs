using Avalonia;
using XemuXManager.Logging;
using XemuXManager.Xemu;

namespace XemuXManager.BigScreen;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Directory.CreateDirectory(XemuAppDataPaths.RootDirectory);
        Logger.Initialize(Path.Combine(XemuAppDataPaths.RootDirectory, "logs"));
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}