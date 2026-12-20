using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using XemuXManager.BigScreen.ViewModels;
using XemuXManager.Services;
using XemuXManager.Logging;
using XemuXManager.Xemu;

namespace XemuXManager.BigScreen.Views;

public partial class BigScreenSettingsPage : UserControl
{
    private readonly XemuLibraryDisplaySettings _displaySettings;
    private readonly XemuThemeService _themeService;
    private readonly BigScreenXemuSettingsViewModel _settingsViewModel;
    private readonly BigScreenXemuSettingsView _settingsView;
    private readonly bool _isPerGame;
    private BigScreenFileBrowserViewModel? _fileBrowserViewModel;
    private BigScreenXemuSettingRow? _browsingRow;
    private bool _isLoading = true;
    private bool _isZoomSelected;
    private bool _isThemeSelected;
    private bool _isLoadingTheme = true;
    private readonly bool _globalOnly;

    public BigScreenSettingsPage()
        : this(null, false)
    {
    }

    public BigScreenSettingsPage(GameEntry? game)
        : this(game, false)
    {
    }

    public BigScreenSettingsPage(GameEntry? game, bool globalOnly)
    {
        InitializeComponent();
        _globalOnly = globalOnly;
        _displaySettings = XemuXManager.App.Services.GetRequiredService<XemuLibraryDisplaySettings>();
        _themeService = XemuXManager.App.Services.GetRequiredService<XemuThemeService>();
        _isPerGame = game is not null;
        ThemePickerBorder.IsVisible = !_isPerGame && !_globalOnly;
        ZoomFocusBorder.IsVisible = !_isPerGame && !_globalOnly;
        ThemeComboBox.SelectedItem = ThemeComboBox.Items
            .OfType<ComboBoxItem>()
            .First(item => item.Tag?.ToString() == _themeService.CurrentTheme.ToString());
        _isLoadingTheme = false;
        _settingsViewModel = new BigScreenXemuSettingsViewModel(game);
        _settingsView = new BigScreenXemuSettingsView();
        _settingsView.Bind(_settingsViewModel);
        _settingsViewModel.RowSelectionChanged += OnSettingsRowSelectionChanged;
        _settingsViewModel.BrowseRequested += OpenFileBrowser;
        XemuSettingsHost.Content = _settingsView;
        if (_isPerGame)
        {
            ZoomFocusBorder.IsVisible = false;
            SettingsSubtitleText.Text = "Choose a setting to see its description. A edits; X saves; Y resets to global.";
        }
        else
        {
            SettingsSubtitleText.Text = _globalOnly
                ? "Configure the global Xemu settings used by your games."
                : SettingsSubtitleText.Text;
            SettingsTitleText.Text = _globalOnly
                ? "Xemu Global Settings"
                : "Settings";
            if (!_globalOnly)
            {
                _ = LoadDisplaySettingsAsync();
            }
        }
    }

    public bool IsFileBrowserOpen
    {
        get
        {
            return _fileBrowserViewModel != null;
        }
    }

    public bool IsEditing
    {
        get
        {
            return _settingsViewModel.IsEditing;
        }
    }

    public bool IsTextSelected
    {
        get
        {
            return _settingsViewModel.IsTextSelected;
        }
    }

    public bool IsPathSelected
    {
        get
        {
            return _settingsViewModel.IsPathSelected;
        }
    }

    public bool IsZoomSelected
    {
        get
        {
            return _isZoomSelected;
        }
    }

    public bool IsThemeSelected
    {
        get
        {
            return _isThemeSelected;
        }
    }

    public bool IsThemeDropdownOpen
    {
        get
        {
            return ThemeComboBox.IsDropDownOpen;
        }
    }

    public bool IsResetDefaultsSelected
    {
        get
        {
            return _settingsViewModel.IsResetDefaultsSelected;
        }
    }

    public bool IsResetDefaultsConfirmationOpen
    {
        get
        {
            return _settingsViewModel.IsResetDefaultsConfirmationOpen;
        }
    }

    public bool IsResetDefaultsConfirmSelected
    {
        get
        {
            return _settingsViewModel.IsResetDefaultsConfirmSelected;
        }
    }

    public event Action<TextBox>? TextInputRequested;

    public Task SaveXemuSettingsAsync() => _settingsViewModel.SaveSettingsAsync();

    public Task RestoreXemuDefaultsAsync() => _settingsViewModel.RestoreDefaultsAsync();

    public Task ResetToGlobalAsync() => _settingsViewModel.ResetToGlobalAsync();

    public void FocusFirstSetting()
    {
        SetZoomSelected(false);
        SetThemeSelected(false);
        _settingsViewModel.FocusFirstSetting();
    }

    public void MoveSelectionByDirection(int horizontal, int vertical)
    {
        if (_fileBrowserViewModel is not null)
        {
            _fileBrowserViewModel.MoveSelectionByDirection(horizontal, vertical);
            return;
        }

        if (!_isPerGame && !_globalOnly && _isThemeSelected)
        {
            if (ThemeComboBox.IsDropDownOpen)
            {
                int direction = vertical != 0 ? vertical : horizontal;
                if (direction != 0)
                {
                    MoveThemeSelection(direction);
                }
            }
            else if (vertical < 0)
            {
                SetThemeSelected(false);
            }
            else if (horizontal != 0)
            {
                ThemeComboBox.IsDropDownOpen = true;
                MoveThemeSelection(horizontal);
            }

            return;
        }

        if (!_isPerGame && !_globalOnly && _isZoomSelected)
        {
            if (horizontal != 0)
            {
                AdjustZoom(horizontal * 0.05);
            }

            if (vertical > 0)
            {
                SetZoomSelected(false);
            }

            return;
        }

        if (!_isPerGame
            && !_globalOnly
            && vertical > 0
            && _settingsViewModel.Rows.Count > 0
            && ReferenceEquals(
                _settingsViewModel.SelectedRow,
                _settingsViewModel.Rows[_settingsViewModel.Rows.Count - 1]))
        {
            SetThemeSelected(true);
            return;
        }

        if (!_isPerGame && !_globalOnly && vertical < 0 && _settingsViewModel.IsFirstRowSelected)
        {
            SetZoomSelected(true);
            return;
        }

        _settingsViewModel.MoveSelectionByDirection(horizontal, vertical);
    }

    public void ActivateSelected()
    {
        if (_fileBrowserViewModel is not null)
        {
            _fileBrowserViewModel.ActivateSelectedEntry();
            return;
        }

        if (!_isPerGame && _isThemeSelected)
        {
            ThemeComboBox.IsDropDownOpen = !ThemeComboBox.IsDropDownOpen;
            return;
        }

        if (!_isPerGame && _isZoomSelected)
        {
            AdjustZoom(0.05);
            return;
        }

        bool isTextSelected = _settingsViewModel.IsTextSelected;
        _settingsViewModel.ActivateSelectedRow();
        if (isTextSelected)
        {
            Dispatcher.UIThread.Post(() =>
            {
                TextBox? textBox = _settingsView.GetVisualDescendants()
                    .OfType<TextBox>()
                    .FirstOrDefault(candidate => candidate.IsFocused && !candidate.IsReadOnly);
                if (textBox is not null)
                {
                    TextInputRequested?.Invoke(textBox);
                }
            }, DispatcherPriority.Loaded);
        }
    }

    public bool HandleBack()
    {
        if (_fileBrowserViewModel is not null)
        {
            return _fileBrowserViewModel.NavigateBack();
        }

        if (!_isPerGame && _isThemeSelected)
        {
            if (ThemeComboBox.IsDropDownOpen)
            {
                ThemeComboBox.IsDropDownOpen = false;
            }
            else
            {
                SetThemeSelected(false);
            }

            return true;
        }

        return _settingsViewModel.HandleBack();
    }

    private void OpenFileBrowser(BigScreenXemuSettingRow row)
    {
        CloseFileBrowser();
        string? initialPath = Convert.ToString(row.GetCurrentValue());
        BigScreenFileBrowserViewModel browserViewModel = new BigScreenFileBrowserViewModel(row.Label, initialPath, row.IsFolderPath);
        _browsingRow = row;
        browserViewModel.PathSelected += OnBrowserPathSelected;
        browserViewModel.CancelRequested += CloseFileBrowser;

        _fileBrowserViewModel = browserViewModel;
        FileBrowserHost.Content = new BigScreenFileBrowserView
        {
            DataContext = browserViewModel
        };
        FileBrowserOverlay.IsVisible = true;
        _ = browserViewModel.InitializeAsync();
    }

    private void CloseFileBrowser()
    {
        if (_fileBrowserViewModel is not null)
        {
            _fileBrowserViewModel.PathSelected -= OnBrowserPathSelected;
            _fileBrowserViewModel.CancelRequested -= CloseFileBrowser;
            _fileBrowserViewModel = null;
        }

        _browsingRow = null;
        FileBrowserOverlay.IsVisible = false;
        FileBrowserHost.Content = null;
    }

    private void OnBrowserPathSelected(string path)
    {
        if (_browsingRow is BigScreenXemuSettingRow row)
        {
            row.SetPath(path);
        }

        CloseFileBrowser();
    }

    private void OnSettingsRowSelectionChanged(BigScreenXemuSettingRow row)
        => SetZoomSelected(false);

    private void AdjustZoom(double amount)
        => ZoomSlider.Value = Math.Clamp(
            ZoomSlider.Value + amount,
            XemuLibraryDisplaySettings.MinimumZoom,
            XemuLibraryDisplaySettings.MaximumZoom);

    private void SetZoomSelected(bool selected)
    {
        if (_isZoomSelected == selected)
        {
            return;
        }

        _isZoomSelected = selected;
        ZoomFocusBorder.Classes.Set("selected", selected);
    }

    private void SetThemeSelected(bool selected)
    {
        if (_isThemeSelected == selected)
        {
            return;
        }

        _isThemeSelected = selected;
        if (selected)
        {
            ThemePickerBorder.Classes.Add("selected");
            ThemeComboBox.Focus();
        }
        else
        {
            ThemePickerBorder.Classes.Remove("selected");
            ThemeComboBox.IsDropDownOpen = false;
        }
    }

    private void MoveThemeSelection(int direction)
    {
        int nextIndex = Math.Clamp(
            ThemeComboBox.SelectedIndex + direction,
            0,
            ThemeComboBox.Items.Count - 1);
        ThemeComboBox.SelectedIndex = nextIndex;
    }

    private async void OnThemeSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingTheme
            || ThemeComboBox.SelectedItem is not ComboBoxItem { Tag: string themeName })
        {
            return;
        }

        if (!Enum.TryParse(themeName, true, out XemuTheme theme))
        {
            ThemeStatusText.Text = "The selected theme is not supported.";
            return;
        }

        try
        {
            await _themeService.SetThemeAsync(theme);
            ThemeStatusText.Text = $"{themeName} theme applied.";
        }
        catch (Exception ex)
        {
            Logger.Error<BigScreenSettingsPage>("Could not save the selected Big Screen theme.");
            Logger.LogExceptionDetails<BigScreenSettingsPage>(ex);
            ThemeStatusText.Text = "Could not save the selected theme.";
            ThemeComboBox.SelectedItem = ThemeComboBox.Items
                .OfType<ComboBoxItem>()
                .First(item => item.Tag?.ToString() == _themeService.CurrentTheme.ToString());
        }
    }

    private async Task LoadDisplaySettingsAsync()
    {
        try
        {
            await _displaySettings.LoadAsync();
            ZoomSlider.Value = _displaySettings.ZoomLevel;
            ZoomValueText.Text = $"{_displaySettings.ZoomLevel:P0}";
            StatusText.Text = _displaySettings.LoadWarning ?? string.Empty;
        }
        catch (Exception ex)
        {
            Logger.Error<BigScreenSettingsPage>("Could not load Big Screen library display settings.");
            Logger.LogExceptionDetails<BigScreenSettingsPage>(ex);
            StatusText.Text = "Could not load the saved grid size.";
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

        try
        {
            _displaySettings.SetZoomLevel(e.NewValue);
            await _displaySettings.SaveAsync();
            ZoomValueText.Text = $"{e.NewValue:P0}";
            StatusText.Text = "UI zoom saved.";
        }
        catch (Exception ex)
        {
            Logger.Error<BigScreenSettingsPage>("Could not save the Big Screen library grid size.");
            Logger.LogExceptionDetails<BigScreenSettingsPage>(ex);
            StatusText.Text = "Could not save the grid size.";
        }
    }
}