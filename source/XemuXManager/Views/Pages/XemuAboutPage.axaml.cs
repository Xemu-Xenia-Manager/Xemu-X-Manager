using System.Diagnostics;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using XemuXManager.Logging;
using XemuXManager.Services;
using XemuXManager.Xemu;

namespace XemuXManager.Views.Pages;

public partial class XemuAboutPage : UserControl
{
    private readonly XemuBackend _backend;
    private readonly XemuManagerUpdateService _managerUpdateService;
    private readonly Version _managerVersion;
    private string? _latestManagerVersion;
    private bool _managerUpdateAvailable;
    private bool _xemuUpdateAvailable;

    public XemuAboutPage()
    {
        InitializeComponent();
        _backend = App.Services.GetRequiredService<XemuBackend>();
        _managerUpdateService = App.Services.GetRequiredService<XemuManagerUpdateService>();
        _managerVersion = typeof(XemuAboutPage).Assembly.GetName().Version ?? new Version(0, 0, 0);
        ManagerVersionText.Text = _managerVersion.ToString(3);
        InstalledXemuVersionText.Text = _backend.GetInstalledVersion() ?? "Not installed";
        _ = CheckForUpdatesAsync();
    }

    public event Action<bool>? UpdateAvailabilityChanged;

    private async void OnManagerUpdateClick(object? sender, RoutedEventArgs e)
    {
        ManagerUpdateButton.IsEnabled = false;
        try
        {
            await CheckManagerUpdateAsync();
            if (_managerUpdateAvailable)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = XemuManagerUpdateService.LatestReleaseUrl,
                    UseShellExecute = true
                });
                StatusText.Text = $"Xemu X Manager {_latestManagerVersion} is available.";
            }
            else
            {
                StatusText.Text = "Xemu X Manager is up to date.";
            }
        }
        catch (Exception ex)
        {
            Logger.Error<XemuAboutPage>("Could not check or open the latest Xemu X Manager release.");
            Logger.LogExceptionDetails<XemuAboutPage>(ex);
            StatusText.Text = "Could not check for a Xemu X Manager update.";
        }
        finally
        {
            ManagerUpdateButton.IsEnabled = true;
        }
    }

    private async void OnXemuUpdateClick(object? sender, RoutedEventArgs e)
    {
        XemuUpdateButton.IsEnabled = false;
        try
        {
            StatusText.Text = "Checking for Xemu updates...";
            LatestXemuVersionText.Text = await _backend.GetLatestVersionAsync();
            if (await _backend.IsUpdateAvailableAsync())
            {
                StatusText.Text = $"Updating Xemu to {LatestXemuVersionText.Text}...";
                await _backend.UpdateAsync();
                InstalledXemuVersionText.Text = _backend.GetInstalledVersion() ?? "Not installed";
                StatusText.Text = $"Xemu updated to {InstalledXemuVersionText.Text}.";
            }
            else
            {
                StatusText.Text = "Xemu is up to date.";
            }

            _xemuUpdateAvailable = false;
            UpdateAvailabilityChanged?.Invoke(_managerUpdateAvailable);
        }
        catch (Exception ex)
        {
            Logger.Error<XemuAboutPage>("Could not update Xemu from the About page.");
            Logger.LogExceptionDetails<XemuAboutPage>(ex);
            StatusText.Text = "Could not check for or install the Xemu update.";
            LatestXemuVersionText.Text = "Unavailable";
        }
        finally
        {
            XemuUpdateButton.IsEnabled = true;
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        try
        {
            await CheckManagerUpdateAsync();
        }
        catch (Exception ex)
        {
            Logger.Warning<XemuAboutPage>("Could not automatically check the latest Xemu X Manager version.");
            Logger.LogExceptionDetails<XemuAboutPage>(ex);
        }

        await CheckXemuUpdateAsync();
    }

    private async Task CheckManagerUpdateAsync()
    {
        (string latestVersion, bool isUpdateAvailable) =
            await _managerUpdateService.CheckForUpdateAsync(_managerVersion);
        _latestManagerVersion = latestVersion;
        _managerUpdateAvailable = isUpdateAvailable;
        ToolTip.SetTip(
            ManagerUpdateButton,
            isUpdateAvailable
                ? $"Xemu X Manager {latestVersion} is available"
                : "Xemu X Manager is up to date");
        UpdateAvailabilityChanged?.Invoke(isUpdateAvailable || _xemuUpdateAvailable);
    }

    private async Task CheckXemuUpdateAsync()
    {
        try
        {
            LatestXemuVersionText.Text = await _backend.GetLatestVersionAsync();
            _xemuUpdateAvailable = await _backend.IsUpdateAvailableAsync();
            ToolTip.SetTip(
                XemuUpdateButton,
                _xemuUpdateAvailable
                    ? $"Xemu {LatestXemuVersionText.Text} is available"
                    : "Xemu is up to date");
            UpdateAvailabilityChanged?.Invoke(_managerUpdateAvailable || _xemuUpdateAvailable);
        }
        catch (Exception ex)
        {
            Logger.Warning<XemuAboutPage>("Could not automatically check the latest Xemu version.");
            Logger.LogExceptionDetails<XemuAboutPage>(ex);
            LatestXemuVersionText.Text = "Unavailable";
        }
    }
}