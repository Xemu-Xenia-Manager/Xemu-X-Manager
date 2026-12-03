using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using XemuXManager.Logging;
using XemuXManager.Xemu;

namespace XemuXManager.Views.Pages;

public partial class XemuAboutPage : UserControl
{
    private readonly XemuBackend _backend;

    public XemuAboutPage()
    {
        InitializeComponent();
        _backend = App.Services.GetRequiredService<XemuBackend>();
        ManagerVersionText.Text = typeof(XemuAboutPage).Assembly.GetName().Version?.ToString(3) ?? "Unknown";
        InstalledXemuVersionText.Text = _backend.GetInstalledVersion() ?? "Not installed";
    }

    private async void OnCheckVersionClick(object? sender, RoutedEventArgs e)
    {
        CheckVersionButton.IsEnabled = false;
        LatestXemuVersionText.Text = "Checking...";
        StatusText.Text = string.Empty;
        try
        {
            LatestXemuVersionText.Text = await _backend.GetLatestVersionAsync();
        }
        catch (Exception ex)
        {
            Logger.Error<XemuAboutPage>("Could not check the latest Xemu version.");
            Logger.LogExceptionDetails<XemuAboutPage>(ex);
            LatestXemuVersionText.Text = "Unavailable";
            StatusText.Text = "Could not check for the latest Xemu version. Check your internet connection and try again.";
        }
        finally
        {
            CheckVersionButton.IsEnabled = true;
        }
    }
}