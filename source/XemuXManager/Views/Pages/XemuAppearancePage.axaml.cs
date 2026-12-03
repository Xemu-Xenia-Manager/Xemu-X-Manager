using Avalonia.Controls;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using XemuXManager.Services;
using XemuXManager.Logging;

namespace XemuXManager.Views.Pages;

public partial class XemuAppearancePage : UserControl
{
    private readonly XemuThemeService _themeService;
    private bool _isInitializing = true;

    public XemuAppearancePage()
    {
        InitializeComponent();
        _themeService = App.Services.GetRequiredService<XemuThemeService>();
        ThemeComboBox.SelectedItem = ThemeComboBox.Items
            .OfType<ComboBoxItem>()
            .First(item => item.Tag?.ToString() == _themeService.CurrentTheme.ToString());
        _isInitializing = false;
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