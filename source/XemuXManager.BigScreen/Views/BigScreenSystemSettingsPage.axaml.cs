using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using XemuXManager.Logging;
using XemuXManager.Services;

namespace XemuXManager.BigScreen.Views;

public partial class BigScreenSystemSettingsPage : UserControl
{
    private readonly XemuLibraryDisplaySettings _displaySettings;
    private readonly XemuSystemSettings _systemSettings;
    private readonly XemuThemeService _themeService;
    private bool _isLoading = true;
    private int _selectedIndex;

    public BigScreenSystemSettingsPage()
    {
        InitializeComponent();
        _displaySettings = XemuXManager.App.Services.GetRequiredService<XemuLibraryDisplaySettings>();
        _systemSettings = XemuXManager.App.Services.GetRequiredService<XemuSystemSettings>();
        _themeService = XemuXManager.App.Services.GetRequiredService<XemuThemeService>();
        StartupToggle.IsChecked = _systemSettings.StartBigScreenOnStartup;
        ThemeComboBox.SelectedItem = ThemeComboBox.Items
            .OfType<ComboBoxItem>()
            .First(item => item.Tag?.ToString() == _themeService.CurrentTheme.ToString());
        UpdateSelection();
        _ = LoadZoomAsync();
    }

    public bool IsThemeDropdownOpen
    {
        get
        {
            return ThemeComboBox.IsDropDownOpen;
        }
    }

    public int SelectedIndex
    {
        get
        {
            return _selectedIndex;
        }
    }

    public void MoveSelectionByDirection(int horizontal, int vertical)
    {
        if (_selectedIndex == 2 && ThemeComboBox.IsDropDownOpen)
        {
            ThemeComboBox.SelectedIndex = Math.Clamp(
                ThemeComboBox.SelectedIndex + (vertical != 0 ? vertical : horizontal),
                0,
                ThemeComboBox.Items.Count - 1);
            return;
        }

        if (horizontal != 0 && _selectedIndex == 0)
        {
            ZoomSlider.Value = Math.Clamp(
                ZoomSlider.Value + horizontal * 0.05,
                XemuLibraryDisplaySettings.MinimumZoom,
                XemuLibraryDisplaySettings.MaximumZoom);
            return;
        }

        if (vertical != 0)
        {
            _selectedIndex = Math.Clamp(_selectedIndex + vertical, 0, 2);
            UpdateSelection();
        }
    }

    public void ActivateSelected()
    {
        if (_selectedIndex == 0)
        {
            ZoomSlider.Value = Math.Clamp(
                ZoomSlider.Value + 0.05,
                XemuLibraryDisplaySettings.MinimumZoom,
                XemuLibraryDisplaySettings.MaximumZoom);
        }
        else if (_selectedIndex == 1)
        {
            StartupToggle.IsChecked = StartupToggle.IsChecked != true;
        }
        else
        {
            ThemeComboBox.IsDropDownOpen = !ThemeComboBox.IsDropDownOpen;
        }
    }

    public bool HandleBack()
    {
        if (!ThemeComboBox.IsDropDownOpen)
        {
            return false;
        }

        ThemeComboBox.IsDropDownOpen = false;
        return true;
    }

    private async Task LoadZoomAsync()
    {
        try
        {
            await _displaySettings.LoadAsync();
            ZoomSlider.Value = _displaySettings.ZoomLevel;
            ZoomValueText.Text = $"{_displaySettings.ZoomLevel:P0}";
        }
        catch (Exception ex)
        {
            Logger.Error<BigScreenSystemSettingsPage>("Could not load Big Screen UI zoom.");
            Logger.LogExceptionDetails<BigScreenSystemSettingsPage>(ex);
            StatusText.Text = "Could not load the saved UI zoom.";
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async void OnZoomChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isLoading)
        {
            return;
        }

        _displaySettings.SetZoomLevel(e.NewValue);
        await _displaySettings.SaveAsync();
        ZoomValueText.Text = $"{e.NewValue:P0}";
        StatusText.Text = "UI zoom saved.";
    }

    private async void OnStartupChanged(object? sender, RoutedEventArgs e)
    {
        if (_isLoading)
        {
            return;
        }

        try
        {
            await _systemSettings.SetStartBigScreenOnStartupAsync(StartupToggle.IsChecked == true);
            StatusText.Text = "Big Screen startup preference saved.";
        }
        catch (Exception ex)
        {
            Logger.Error<BigScreenSystemSettingsPage>("Could not save the Big Screen startup preference.");
            Logger.LogExceptionDetails<BigScreenSystemSettingsPage>(ex);
            StatusText.Text = "Could not save the startup preference.";
        }
    }

    private async void OnThemeSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isLoading || ThemeComboBox.SelectedItem is not ComboBoxItem { Tag: string themeName })
        {
            return;
        }

        try
        {
            if (Enum.TryParse(themeName, true, out XemuTheme theme))
            {
                await _themeService.SetThemeAsync(theme);
                StatusText.Text = $"{themeName} theme applied.";
            }
        }
        catch (Exception ex)
        {
            Logger.Error<BigScreenSystemSettingsPage>("Could not apply the selected theme.");
            Logger.LogExceptionDetails<BigScreenSystemSettingsPage>(ex);
            StatusText.Text = "Could not apply the selected theme.";
        }
    }

    private void UpdateSelection()
    {
        ZoomRow.Classes.Set("selected", _selectedIndex == 0);
        StartupRow.Classes.Set("selected", _selectedIndex == 1);
        ThemeRow.Classes.Set("selected", _selectedIndex == 2);
    }
}