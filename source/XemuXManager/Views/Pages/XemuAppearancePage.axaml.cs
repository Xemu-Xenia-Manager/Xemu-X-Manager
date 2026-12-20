using Avalonia.Controls;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using XemuXManager.Services;
using XemuXManager.Logging;

namespace XemuXManager.Views.Pages;

public partial class XemuAppearancePage : UserControl
{
    private readonly XemuSystemSettings _systemSettings;
    private readonly XemuThemeService _themeService;
    private bool _isInitializing = true;

    public XemuAppearancePage()
    {
        InitializeComponent();
        _systemSettings = App.Services.GetRequiredService<XemuSystemSettings>();
        _themeService = App.Services.GetRequiredService<XemuThemeService>();
        StartBigScreenOnStartupToggle.IsChecked = _systemSettings.StartBigScreenOnStartup;
        ThemeComboBox.SelectedItem = ThemeComboBox.Items
            .OfType<ComboBoxItem>()
            .First(item => item.Tag?.ToString() == _themeService.CurrentTheme.ToString());
        _isInitializing = false;
    }

    private async void OnStartBigScreenOnStartupChanged(object? sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        bool enabled = StartBigScreenOnStartupToggle.IsChecked == true;
        try
        {
            await _systemSettings.SetStartBigScreenOnStartupAsync(enabled);
            StatusText.Text = enabled
                ? "Big Screen will start when Xemu X Manager opens."
                : "Big Screen will not start automatically.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Error<XemuAppearancePage>("Could not save the Big Screen startup preference.");
            Logger.LogExceptionDetails<XemuAppearancePage>(ex);
            StatusText.Text = "Could not save the Big Screen startup preference.";
            _isInitializing = true;
            StartBigScreenOnStartupToggle.IsChecked = _systemSettings.StartBigScreenOnStartup;
            _isInitializing = false;
        }
    }

    private async void OnThemeSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || ThemeComboBox.SelectedItem is not ComboBoxItem { Tag: string themeName })
        {
            return;
        }

        if (!Enum.TryParse(themeName, out XemuTheme theme))
        {
            StatusText.Text = "The selected theme is not supported.";
            return;
        }

        try
        {
            await _themeService.SetThemeAsync(theme);
            StatusText.Text = $"{themeName} theme applied.";
        }
        catch (Exception ex)
        {
            Logger.Error<XemuAppearancePage>("Could not save the selected Xemu X Manager theme.");
            Logger.LogExceptionDetails<XemuAppearancePage>(ex);
            StatusText.Text = "Could not save the selected theme.";
            ThemeComboBox.SelectedItem = ThemeComboBox.Items
                .OfType<ComboBoxItem>()
                .First(item => item.Tag?.ToString() == _themeService.CurrentTheme.ToString());
        }
    }
}