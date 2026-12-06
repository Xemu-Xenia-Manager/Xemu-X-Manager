using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;
using Microsoft.Extensions.DependencyInjection;
using XemuXManager.Logging;
using XemuXManager.Services;
using XemuXManager.Xemu;
using XemuXManager.Views.Pages;

namespace XemuXManager.Views.Shell;

public partial class MainWindow : Window, IXemuNavigationHost
{
    private readonly XemuWindowLayoutSettings _windowLayoutSettings;
    private readonly DispatcherTimer _shellStatusTimer;
    private XemuWindowLayout? _normalWindowLayout;
    private XemuLibraryView? _libraryView;
    private bool _restoringWindowLayout;
    private Process? _bigScreenProcess;

    public MainWindow()
    {
        InitializeComponent();
        _shellStatusTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(10)
        };
        _shellStatusTimer.Tick += OnShellStatusTimerTick;
        _windowLayoutSettings = App.Services.GetRequiredService<XemuWindowLayoutSettings>();
        Opened += OnWindowOpened;
        PositionChanged += (_, _) => CaptureNormalWindowLayout();
        SizeChanged += (_, _) => CaptureNormalWindowLayout();
        Closing += OnWindowClosing;
        ShowDashboard();
    }

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        _restoringWindowLayout = true;
        try
        {
            XemuWindowLayout? saved = _windowLayoutSettings.Load();
            if (saved != null)
            {
                Width = Math.Max(MinWidth, saved.Width);
                Height = Math.Max(MinHeight, saved.Height);
                bool positionVisible = Screens.All.Any(screen =>
                    saved.X >= screen.Bounds.X
                    && saved.X < screen.Bounds.X + screen.Bounds.Width
                    && saved.Y >= screen.Bounds.Y
                    && saved.Y < screen.Bounds.Y + screen.Bounds.Height);

                if (positionVisible)
                {
                    Position = new PixelPoint(saved.X, saved.Y);
                }
                else
                {
                    Logger.Warning<MainWindow>("Saved window position is outside the available screens; using the default position.");
                }

                _normalWindowLayout = positionVisible
                    ? saved with
                    {
                        Width = Width,
                        Height = Height,
                        IsMaximized = false
                    }
                    : new XemuWindowLayout(Position.X, Position.Y, Width, Height, false);

                if (saved.IsMaximized)
                {
                    WindowState = WindowState.Maximized;
                }
            }
        }
        finally
        {
            _restoringWindowLayout = false;
        }

        CaptureNormalWindowLayout();
    }

    private void CaptureNormalWindowLayout()
    {
        if (_restoringWindowLayout || WindowState != WindowState.Normal)
        {
            return;
        }

        _normalWindowLayout = new XemuWindowLayout(
            Position.X,
            Position.Y,
            Width,
            Height,
            false);
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        _shellStatusTimer.Stop();
        CaptureNormalWindowLayout();
        if (_normalWindowLayout == null)
        {
            return;
        }

        try
        {
            _windowLayoutSettings.Save(_normalWindowLayout with
            {
                IsMaximized = WindowState == WindowState.Maximized
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Error<MainWindow>("Could not save window layout.");
            Logger.LogExceptionDetails<MainWindow>(ex);
            ShowShellStatus($"Could not save window layout: {ex.Message}", FAInfoBarSeverity.Error);
        }
    }

    public void ShowDashboard() => PageHost.Content = new XemuDashboardView();

    public void ShowLibrary()
    {
        if (PageHost.Content is not XemuGameInfoPage)
        {
            _libraryView = new XemuLibraryView();
        }

        _libraryView ??= new XemuLibraryView();
        PageHost.Content = _libraryView;
    }

    public void ShowGameInfo(GameEntry game, bool focusRename = false)
    {
        _libraryView ??= new XemuLibraryView();
        XemuLibraryView libraryView = _libraryView;
        PageHost.Content = new XemuGameInfoPage(
            game,
            () => PageHost.Content = libraryView,
            libraryView.RenameGameAsync,
            focusRename);
    }

    public void ShowSettings() => PageHost.Content = new XemuSettingsPage();

    public void ShowPerGameSettings(GameEntry game)
    {
        PerGameSettingsContext.CurrentGame = game;
        PageHost.Content = new XemuPerGameSettingsPage();
    }

    private void OnNavigationItemInvoked(object? sender, FANavigationViewItemInvokedEventArgs e)
    {
        if (e.InvokedItemContainer is not FANavigationViewItem item)
        {
            return;
        }

        switch (item.Tag?.ToString())
        {
            case "Dashboard":
                ShowDashboard();
                break;
            case "XemuLibrary":
                ShowLibrary();
                break;
            case "XemuSettings":
                ShowSettings();
                break;
            case "BigScreen":
                LaunchBigScreen();
                break;
            case "Appearance":
                PageHost.Content = new XemuAppearancePage();
                break;
            case "About":
                PageHost.Content = new XemuAboutPage();
                break;
        }
    }

    private void LaunchBigScreen()
    {
        try
        {
            if (_bigScreenProcess is { HasExited: false })
            {
                ShowShellStatus("Big Screen is already running.", FAInfoBarSeverity.Informational);
                return;
            }

            _bigScreenProcess?.Dispose();
            _bigScreenProcess = null;

            string? executablePath = FindBigScreenExecutable(AppContext.BaseDirectory);
            if (executablePath == null)
            {
                ShowShellStatus(
                    "Big Screen app not found beside the desktop app or in the solution build output.",
                    FAInfoBarSeverity.Warning);
                return;
            }

            _bigScreenProcess = Process.Start(new ProcessStartInfo
            {
                FileName = executablePath,
                WorkingDirectory = Path.GetDirectoryName(executablePath)!,
                UseShellExecute = true
            });

            ShowShellStatus(
                _bigScreenProcess == null ? "Could not start Big Screen." : "Big Screen launched.",
                _bigScreenProcess == null ? FAInfoBarSeverity.Error : FAInfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Logger.Error<MainWindow>("Could not launch the Big Screen app.");
            Logger.LogExceptionDetails<MainWindow>(ex);
            ShowShellStatus($"Could not launch Big Screen: {ex.Message}", FAInfoBarSeverity.Error);
        }
    }

    private void ShowShellStatus(string message, FAInfoBarSeverity severity)
    {
        _shellStatusTimer.Stop();
        ShellStatus.Message = message;
        ShellStatus.Severity = severity;
        ShellStatus.IsOpen = true;
        if (severity is FAInfoBarSeverity.Success or FAInfoBarSeverity.Informational)
        {
            _shellStatusTimer.Start();
        }
    }

    private void OnShellStatusTimerTick(object? sender, EventArgs e)
    {
        _shellStatusTimer.Stop();
        ShellStatus.IsOpen = false;
    }

    internal static string? FindBigScreenExecutable(string baseDirectory)
    {
        string[] executableNames = OperatingSystem.IsWindows()
            ? new[]
            {
                "xemu-x-manager-bigscreen.exe", "XemuXManager.BigScreen.exe"
            }
            : new[]
            {
                "xemu-x-manager-bigscreen", "XemuXManager.BigScreen"
            };

        foreach (string executableName in executableNames)
        {
            string besideDesktopApp = Path.Combine(baseDirectory, executableName);
            if (File.Exists(besideDesktopApp))
            {
                return besideDesktopApp;
            }
        }

        DirectoryInfo outputDirectory = new DirectoryInfo(
            Path.GetFullPath(baseDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string? runtimeIdentifier = null;
        if (outputDirectory.Parent is DirectoryInfo frameworkDirectory
            && frameworkDirectory.Name.StartsWith("net", StringComparison.OrdinalIgnoreCase)
            && outputDirectory.Name.Contains('-'))
        {
            runtimeIdentifier = outputDirectory.Name;
            outputDirectory = frameworkDirectory;
        }

        string targetFramework = outputDirectory.Name;
        string configuration = outputDirectory.Parent?.Name ?? string.Empty;

        for (DirectoryInfo? directory = outputDirectory; directory != null; directory = directory.Parent)
        {
            string outputPath = Path.Combine(
                directory.FullName,
                "source",
                "XemuXManager.BigScreen",
                "bin",
                configuration,
                targetFramework);

            if (runtimeIdentifier != null)
            {
                foreach (string executableName in executableNames)
                {
                    string runtimeCandidate = Path.Combine(outputPath, runtimeIdentifier, executableName);
                    if (File.Exists(runtimeCandidate))
                    {
                        return runtimeCandidate;
                    }
                }
            }

            foreach (string executableName in executableNames)
            {
                string candidate = Path.Combine(outputPath, executableName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }
}