using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using XemuXManager.BigScreen.Input;
using XemuXManager.Services;
using XemuXManager.Views.Dialogs;
using XemuXManager.Views.Pages;
using XemuXManager.Xemu;

namespace XemuXManager.BigScreen.Views;

public partial class BigScreenWindow : Window, IXemuNavigationHost
{
    private readonly GamepadController _gamepad = new GamepadController();
    private readonly DispatcherTimer _gamepadTimer;
    private readonly DispatcherTimer _startupOverlayTimer;
    private readonly XemuBackend _backend;
    private Control? _returnPage;
    private XemuLibraryView? _libraryView;
    private XemuDashboardView? _dashboardView;
    private BigScreenXemuGameDetailsOverlay? _gameDetailsOverlay;
    private GamepadKeyboardOverlay? _keyboardOverlay;
    private BigScreenStartupView? _startupView;
    private ushort _previousButtons;
    private int _previousNavigationHorizontal;
    private int _previousNavigationVertical;
    private DateTime _nextNavigationRepeatAt;
    private bool _isStarting = true;

    private IGamepadNavigableDialog? ActiveGamepadDialog
    {
        get
        {
            return _gameDetailsOverlay?.ActiveGamepadDialog
                   ?? (PageHost.Content as XemuLibraryView)?.ActiveGamepadDialog;
        }
    }

    public BigScreenWindow()
    {
        InitializeComponent();
        _backend = XemuXManager.App.Services.GetRequiredService<XemuBackend>();
        _gamepadTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        _gamepadTimer.Tick += OnGamepadTick;
        if (OperatingSystem.IsWindows())
        {
            _gamepadTimer.Start();
        }

        _startupOverlayTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(10)
        };
        _startupOverlayTimer.Tick += OnStartupOverlayTimerTick;
        Opened += OnWindowOpened;

        _dashboardView = CreateDashboardView();
        PageHost.Content = _dashboardView;
        _startupView = new BigScreenStartupView();
        StartupOverlay.Content = _startupView;
        StartupOverlay.IsVisible = true;
        UpdateControllerHints();
    }

    public void ShowDashboard()
    {
        DismissKeyboard();
        CloseGameDetailsOverlay();
        _returnPage = null;
        _dashboardView ??= CreateDashboardView();
        NavigationBar.IsVisible = false;
        PageHost.Content = _dashboardView;
        _dashboardView.RefreshDisplaySettings();
        _ = _dashboardView.RefreshRecentGamesAsync();
        _dashboardView.FocusSelectedGame();
        UpdateControllerHints();
    }

    public void ShowLibrary()
    {
        DismissKeyboard();
        CloseGameDetailsOverlay();
        _returnPage = null;
        NavigationBar.IsVisible = true;
        if (PageHost.Content is not XemuGameInfoPage)
        {
            _libraryView = new XemuLibraryView(true);
        }

        _libraryView ??= new XemuLibraryView(true);
        _libraryView.RefreshDisplaySettings();
        PageHost.Content = _libraryView;
        Dispatcher.UIThread.Post(() =>
        {
            if (ReferenceEquals(PageHost.Content, _libraryView))
            {
                _libraryView.FocusGameSelection();
            }
        }, DispatcherPriority.Loaded);
        UpdateControllerHints();
    }

    public void ShowGameInfo(GameEntry game, bool focusRename = false)
    {
        DismissKeyboard();
        _libraryView ??= new XemuLibraryView(true);
        ShowGameDetails(
            game,
            false,
            false,
            focusRename);
    }

    public void ShowSettings()
    {
        DismissKeyboard();
        CloseGameDetailsOverlay();
        if (PageHost.Content is BigScreenSettingsMenuPage)
        {
            return;
        }

        _returnPage = PageHost.Content as Control;
        NavigationBar.IsVisible = true;
        BigScreenSettingsMenuPage menuPage = new BigScreenSettingsMenuPage();
        menuPage.SystemSettingsRequested += ShowSystemSettings;
        menuPage.XemuGlobalSettingsRequested += ShowXemuGlobalSettings;
        PageHost.Content = menuPage;
        UpdateControllerHints();
    }

    private void ShowSystemSettings()
    {
        BigScreenSettingsMenuPage? menuPage = PageHost.Content as BigScreenSettingsMenuPage;
        _returnPage = menuPage ?? PageHost.Content as Control;
        PageHost.Content = new BigScreenSystemSettingsPage();
        UpdateControllerHints();
    }

    private void ShowXemuGlobalSettings()
    {
        BigScreenSettingsMenuPage? menuPage = PageHost.Content as BigScreenSettingsMenuPage;
        _returnPage = menuPage ?? PageHost.Content as Control;
        BigScreenSettingsPage settingsPage = new BigScreenSettingsPage(null, true);
        settingsPage.TextInputRequested += OpenGamepadKeyboard;
        PageHost.Content = settingsPage;
        Dispatcher.UIThread.Post(() =>
        {
            if (ReferenceEquals(PageHost.Content, settingsPage))
            {
                settingsPage.FocusFirstSetting();
            }
        }, DispatcherPriority.Loaded);
        UpdateControllerHints();
    }

    public void ShowPerGameSettings(GameEntry game)
    {
        DismissKeyboard();
        ShowGameDetails(game, true, true, false);
    }

    private void ShowGameDetails(
        GameEntry game,
        bool startOnPerGameSettings,
        bool openTabImmediately,
        bool focusRename)
    {
        CloseGameDetailsOverlay();
        _libraryView ??= new XemuLibraryView(true);
        BigScreenXemuGameDetailsOverlay overlay = new BigScreenXemuGameDetailsOverlay(
            game, _libraryView.RenameGameAsync, startOnPerGameSettings, openTabImmediately, focusRename);
        overlay.CloseRequested += CloseGameDetailsOverlay;
        overlay.TextInputRequested += OpenGamepadKeyboard;
        _gameDetailsOverlay = overlay;
        GameDetailsOverlayHost.Content = overlay;
        GameDetailsOverlayHost.IsVisible = true;
        UpdateControllerHints();
    }

    private void CloseGameDetailsOverlay()
    {
        if (_gameDetailsOverlay is null)
        {
            return;
        }

        _gameDetailsOverlay.CloseRequested -= CloseGameDetailsOverlay;
        _gameDetailsOverlay.TextInputRequested -= OpenGamepadKeyboard;
        _gameDetailsOverlay = null;
        GameDetailsOverlayHost.IsVisible = false;
        GameDetailsOverlayHost.Content = null;

        if (PageHost.Content is XemuDashboardView dashboard)
        {
            dashboard.FocusSelectedGame();
        }
        else if (PageHost.Content is XemuLibraryView library)
        {
            library.FocusGameSelection();
        }

        UpdateControllerHints();
    }

    private async void OnWindowOpened(object? sender, EventArgs e)
    {
        SetupCheckResult setup = await _backend.GetSetupStatusAsync();
        if (!setup.Complete)
        {
            _startupView?.ShowMissingFiles(
                setup.Steps.Where(step => !step.IsComplete).Select(step => step.Name));
            return;
        }

        _startupOverlayTimer.Start();
    }

    private void OnStartupOverlayTimerTick(object? sender, EventArgs e)
    {
        _startupOverlayTimer.Stop();
        _isStarting = false;
        StartupOverlay.IsVisible = false;
        NavigationBar.IsVisible = false;
        _dashboardView?.FocusSelectedGame();
        UpdateControllerHints();
    }

    private XemuDashboardView CreateDashboardView()
    {
        XemuDashboardView dashboard = new XemuDashboardView(true);
        dashboard.SettingsRequested += ShowSettings;
        dashboard.QuitRequested += Close;
        return dashboard;
    }

    private void OnGamepadTick(object? sender, EventArgs e)
    {
        if (_backend.IsGameRunning)
        {
            _previousButtons = _gamepad.TryGetInput(
                out ushort currentButtons,
                out _,
                out _,
                out _)
                ? currentButtons
                : (ushort)0;
            ResetNavigationRepeat();
            return;
        }

        if (!_gamepad.TryGetInput(
                out ushort buttons,
                out short leftThumbX,
                out short leftThumbY,
                out short rightThumbY))
        {
            _previousButtons = 0;
            ResetNavigationRepeat();
            return;
        }

        ushort pressed = (ushort)(buttons & ~_previousButtons);
        _previousButtons = buttons;

        int dpadHorizontal = (buttons & GamepadController.DpadLeft) != 0
            ? -1
            : (buttons & GamepadController.DpadRight) != 0
                ? 1
                : 0;
        int dpadVertical = (buttons & GamepadController.DpadUp) != 0
            ? -1
            : (buttons & GamepadController.DpadDown) != 0
                ? 1
                : 0;
        int horizontal = dpadHorizontal != 0 ? dpadHorizontal : GetThumbStickDirection(leftThumbX);
        int vertical = dpadVertical != 0 ? dpadVertical : -GetThumbStickDirection(leftThumbY);
        int rightThumbDirection = GetThumbStickDirection(rightThumbY);
        if (!ShouldRepeatNavigation(horizontal, vertical))
        {
            horizontal = 0;
            vertical = 0;
        }

        if (pressed == 0 && horizontal == 0 && vertical == 0 && rightThumbDirection == 0)
        {
            if (ActiveGamepadDialog is not null)
            {
                UpdateControllerHints();
            }

            return;
        }

        if (_keyboardOverlay is not null)
        {
            _keyboardOverlay.MoveSelectionByDirection(horizontal, vertical);

            if ((pressed & GamepadController.ButtonA) != 0)
            {
                _keyboardOverlay.ActivateSelectedKey();
            }
            else if ((pressed & GamepadController.ButtonY) != 0)
            {
                _keyboardOverlay.DeletePreviousCharacter();
            }
            else if ((pressed & GamepadController.ButtonX) != 0)
            {
                _keyboardOverlay.Confirm();
            }
            else if ((pressed & GamepadController.ButtonStart) != 0)
            {
                _keyboardOverlay.ToggleCapsLock();
            }
            else if ((pressed & GamepadController.ButtonB) != 0)
            {
                _keyboardOverlay.Cancel();
            }

            return;
        }

        if (ActiveGamepadDialog is IGamepadNavigableDialog dialog)
        {
            if (horizontal != 0 || vertical != 0)
            {
                dialog.MoveSelectionByDirection(horizontal, vertical);
            }

            if ((pressed & GamepadController.ButtonA) != 0)
            {
                dialog.ActivateSelected();
            }
            else if ((pressed & GamepadController.ButtonB) != 0)
            {
                dialog.Cancel();
            }

            UpdateControllerHints();
            return;
        }

        if (_isStarting)
        {
            if ((pressed & GamepadController.ButtonB) != 0)
            {
                Close();
            }

            return;
        }

        if (_gameDetailsOverlay is not null)
        {
            if (!_gameDetailsOverlay.IsTabSelecting && _gameDetailsOverlay.IsGameInfoTabActive)
            {
                _gameDetailsOverlay.ScrollGameInfoByRightThumb(rightThumbY);
            }

            if (horizontal != 0 || vertical != 0)
            {
                if (_gameDetailsOverlay.IsTabSelecting)
                {
                    _gameDetailsOverlay.MoveTabSelectionByDirection(horizontal, vertical);
                }
                else if (_gameDetailsOverlay.IsPerGameSettingsTabActive)
                {
                    _gameDetailsOverlay.MovePerGameSettingsSelection(horizontal, vertical);
                }
                else
                {
                    MoveFocusWithinPage(horizontal, vertical);
                }
            }

            if ((pressed & GamepadController.ButtonA) != 0)
            {
                if (_gameDetailsOverlay.IsTabSelecting)
                {
                    _gameDetailsOverlay.ActivateSelectedTab();
                }
                else if (_gameDetailsOverlay.IsPerGameSettingsTabActive)
                {
                    _gameDetailsOverlay.ActivatePerGameSettingsSelection();
                }
                else
                {
                    ActivateFocusedControl();
                    if (_keyboardOverlay is not null)
                    {
                        UpdateControllerHints();
                        return;
                    }
                }
            }

            if ((pressed & GamepadController.ButtonX) != 0)
            {
                _ = _gameDetailsOverlay.HandleXAsync();
            }

            if ((pressed & GamepadController.ButtonY) != 0)
            {
                _ = _gameDetailsOverlay.HandleYAsync();
            }

            if ((pressed & GamepadController.ButtonB) != 0)
            {
                if (_gameDetailsOverlay.IsPerGameSettingsTabActive
                    && _gameDetailsOverlay.HandlePerGameSettingsBack())
                {
                    UpdateControllerHints();
                    return;
                }

                _gameDetailsOverlay.HandleBack();
                UpdateControllerHints();
                return;
            }

            if ((pressed & GamepadController.ButtonStart) != 0)
            {
                ShowSettings();
                return;
            }

            UpdateControllerHints();
            return;
        }

        XemuLibraryView? library = PageHost.Content as XemuLibraryView;
        XemuDashboardView? dashboard = PageHost.Content as XemuDashboardView;
        XemuGameInfoPage? gameInfo = PageHost.Content as XemuGameInfoPage;
        BigScreenSettingsPage? settingsPage = PageHost.Content as BigScreenSettingsPage;
        BigScreenSystemSettingsPage? systemSettingsPage = PageHost.Content as BigScreenSystemSettingsPage;
        BigScreenSettingsMenuPage? settingsMenuPage = PageHost.Content as BigScreenSettingsMenuPage;
        XemuPerGameSettingsPage? perGameSettingsPage = PageHost.Content as XemuPerGameSettingsPage;
        if (library != null)
        {
            if (horizontal != 0 || vertical != 0)
            {
                if (!library.MoveSelectionByDirection(horizontal, vertical))
                {
                    MoveFocusWithinPage(horizontal, vertical);
                }
            }
        }
        else if (dashboard != null)
        {
            if (horizontal != 0 || vertical != 0)
            {
                dashboard.MoveSelectionByDirection(horizontal, vertical);
            }
        }
        else if (settingsPage != null)
        {
            if (horizontal != 0 || vertical != 0)
            {
                settingsPage.MoveSelectionByDirection(horizontal, vertical);
            }
        }
        else if (systemSettingsPage != null)
        {
            if (horizontal != 0 || vertical != 0)
            {
                systemSettingsPage.MoveSelectionByDirection(horizontal, vertical);
            }
        }
        else if (settingsMenuPage != null && vertical != 0)
        {
            settingsMenuPage.MoveSelection(vertical);
        }
        else if (gameInfo is not null)
        {
            if (rightThumbDirection != 0)
            {
                gameInfo.ScrollByRightThumb(rightThumbY);
            }

            if (horizontal != 0 || vertical != 0)
            {
                MoveFocusWithinPage(horizontal, vertical);
            }
        }
        else if (horizontal != 0 || vertical != 0)
        {
            MoveFocusWithinPage(horizontal, vertical);
        }

        if (settingsPage?.IsFileBrowserOpen == true)
        {
            if ((pressed & GamepadController.ButtonA) != 0)
            {
                settingsPage.ActivateSelected();
            }

            if ((pressed & GamepadController.ButtonB) != 0)
            {
                settingsPage.HandleBack();
            }

            UpdateControllerHints();
            return;
        }

        if ((pressed & GamepadController.ButtonA) != 0)
        {
            if (library != null)
            {
                if (library.IsGameSelectionFocused)
                {
                    library.FocusGameSelection();
                    _ = library.LaunchCurrentGameAsync();
                }
                else
                {
                    ActivateFocusedControl();
                }
            }
            else if (dashboard != null)
            {
                _ = dashboard.ActivateCurrentSelectionAsync();
            }
            else if (gameInfo != null)
            {
                ActivateFocusedControl();
            }
            else if (settingsPage is not null)
            {
                settingsPage.ActivateSelected();
            }
            else if (systemSettingsPage is not null)
            {
                systemSettingsPage.ActivateSelected();
            }
            else if (settingsMenuPage is not null)
            {
                settingsMenuPage.ActivateSelected();
            }
            else
            {
                ActivateFocusedControl();
            }
        }

        if ((pressed & GamepadController.ButtonX) != 0)
        {
            if (library is not null)
            {
                library.CycleBigScreenSort();
            }
            else if (settingsPage is not null)
            {
                _ = settingsPage.SaveXemuSettingsAsync();
            }
            else if (perGameSettingsPage is not null)
            {
                _ = perGameSettingsPage.SaveSettingsAsync();
            }
            else
            {
                dashboard?.OpenCurrentGameSettings();
                gameInfo?.OpenCurrentGameSettings();
            }
        }

        if ((pressed & GamepadController.ButtonY) != 0)
        {
            if (library is not null)
            {
                if (library.CurrentGame is GameEntry selectedGame)
                {
                    ShowGameInfo(selectedGame);
                }
            }
            else if (settingsPage is not null)
            {
                _ = settingsPage.RestoreXemuDefaultsAsync();
            }
            else if (perGameSettingsPage is not null)
            {
                _ = perGameSettingsPage.ResetToGlobalAsync();
            }
            else if (gameInfo is not null)
            {
                gameInfo.OpenGameFolder();
            }
            else
            {
                dashboard?.OpenCurrentGameInfo();
            }
        }

        if ((pressed & GamepadController.ButtonSelect) != 0 && library is not null)
        {
            _ = library.ToggleBigScreenViewAsync();
        }

        if ((pressed & GamepadController.ButtonStart) != 0)
        {
            ShowSettings();
        }

        if ((pressed & GamepadController.ButtonB) != 0)
        {
            if (systemSettingsPage?.HandleBack() == true)
            {
                UpdateControllerHints();
                return;
            }

            if (settingsPage is not null && settingsPage.HandleBack())
            {
                UpdateControllerHints();
                return;
            }

            ReturnFromCurrentPage();
        }

        UpdateControllerHints();
    }

    private static int GetThumbStickDirection(short axis)
    {
        const int deadzone = 7849;
        return axis > deadzone ? 1 : axis < -deadzone ? -1 : 0;
    }

    private bool ShouldRepeatNavigation(int horizontal, int vertical)
    {
        if (horizontal == 0 && vertical == 0)
        {
            ResetNavigationRepeat();
            return false;
        }

        DateTime now = DateTime.UtcNow;
        if (horizontal != _previousNavigationHorizontal
            || vertical != _previousNavigationVertical)
        {
            _previousNavigationHorizontal = horizontal;
            _previousNavigationVertical = vertical;
            _nextNavigationRepeatAt = now.AddMilliseconds(300);
            return true;
        }

        if (now < _nextNavigationRepeatAt)
        {
            return false;
        }

        _nextNavigationRepeatAt = now.AddMilliseconds(140);
        return true;
    }

    private void ResetNavigationRepeat()
    {
        _previousNavigationHorizontal = 0;
        _previousNavigationVertical = 0;
        _nextNavigationRepeatAt = DateTime.MinValue;
    }

    private void MoveFocusWithinPage(int horizontal, int vertical)
    {
        Control[] controls = GetFocusablePageControls();
        if (controls.Length == 0)
        {
            return;
        }

        Control? focused = controls.FirstOrDefault(control => control.IsFocused);
        int direction = vertical != 0 ? vertical : horizontal;
        if (focused is ComboBox { IsDropDownOpen: true } comboBox
            && vertical != 0
            && comboBox.Items.Count > 0)
        {
            int currentIndex = Math.Max(0, comboBox.SelectedIndex);
            comboBox.SelectedIndex = Math.Clamp(currentIndex + direction, 0, comboBox.Items.Count - 1);
            return;
        }

        if (focused is Slider slider && horizontal != 0)
        {
            double step = (slider.Maximum - slider.Minimum) / 20;
            slider.Value = Math.Clamp(slider.Value + step * horizontal, slider.Minimum, slider.Maximum);
            return;
        }

        if (focused is ListBox listBox && vertical != 0 && listBox.Items.Count > 0)
        {
            int nextSelectionIndex = listBox.SelectedIndex < 0
                ? vertical > 0 ? 0 : listBox.Items.Count - 1
                : listBox.SelectedIndex + vertical;
            if (nextSelectionIndex < 0 || nextSelectionIndex >= listBox.Items.Count)
            {
                FocusAdjacentControl(controls, listBox, vertical);
                return;
            }

            listBox.SelectedIndex = nextSelectionIndex;
            return;
        }

        int focusedIndex = Array.IndexOf(controls, focused);
        int nextIndex = focusedIndex < 0
            ? direction > 0 ? 0 : controls.Length - 1
            : (focusedIndex + direction + controls.Length) % controls.Length;
        controls[nextIndex].Focus();
    }

    private Control[] GetFocusablePageControls()
    {
        Control root = _gameDetailsOverlay is null ? PageHost : GameDetailsOverlayHost;
        return root.GetVisualDescendants()
            .OfType<Control>()
            .Where(control =>
                control.IsVisible
                && control.IsEnabled
                && control.Focusable
                && (control is Button or TextBox or ComboBox or ToggleButton or Slider or Expander or ListBox
                    || (control is ScrollViewer && control.Name == "GameGridScroll")))
            .ToArray();
    }

    private void ActivateFocusedControl()
    {
        Control? focused = GetFocusablePageControls().FirstOrDefault(control => control.IsFocused);
        switch (focused)
        {
            case TextBox { IsReadOnly: false } textBox:
                OpenGamepadKeyboard(textBox);
                break;
            case ToggleButton toggle:
                toggle.IsChecked = !(toggle.IsChecked ?? false);
                break;
            case Button button:
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                break;
            case ComboBox comboBox:
                comboBox.IsDropDownOpen = !comboBox.IsDropDownOpen;
                break;
            case Expander expander:
                expander.IsExpanded = !expander.IsExpanded;
                break;
            case ListBox listBox when listBox.Items.Count > 0:
                if (listBox.SelectedIndex < 0)
                {
                    listBox.SelectedIndex = 0;
                }
                else
                {
                    FocusAdjacentControl(GetFocusablePageControls(), listBox, 1);
                }

                break;
        }
    }

    private static void FocusAdjacentControl(Control[] controls, Control current, int direction)
    {
        int currentIndex = Array.IndexOf(controls, current);
        int adjacentIndex = currentIndex + direction;
        if (currentIndex >= 0 && adjacentIndex >= 0 && adjacentIndex < controls.Length)
        {
            controls[adjacentIndex].Focus();
        }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (_keyboardOverlay is not null && e.Key == Key.Enter)
        {
            _keyboardOverlay.ActivateSelectedKey();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _keyboardOverlay is not null)
        {
            _keyboardOverlay.Cancel();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _isStarting)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            ReturnFromCurrentPage();
            e.Handled = true;
        }
        else if (e.Key == Key.F1)
        {
            ShowLibrary();
            e.Handled = true;
        }
        else if (e.Key == Key.F2)
        {
            ShowSettings();
            e.Handled = true;
        }
    }

    private void OnLibraryClick(object? sender, RoutedEventArgs e) => ShowLibrary();

    private void OnDashboardClick(object? sender, RoutedEventArgs e) => ShowDashboard();

    private void OnSettingsClick(object? sender, RoutedEventArgs e) => ShowSettings();

    private void OnAppearanceClick(object? sender, RoutedEventArgs e)
    {
        DismissKeyboard();
        CloseGameDetailsOverlay();
        _returnPage = PageHost.Content as Control;
        NavigationBar.IsVisible = true;
        PageHost.Content = new XemuAppearancePage();
        UpdateControllerHints();
    }

    private void OnAboutClick(object? sender, RoutedEventArgs e)
    {
        DismissKeyboard();
        CloseGameDetailsOverlay();
        _returnPage = PageHost.Content as Control;
        NavigationBar.IsVisible = true;
        PageHost.Content = new XemuAboutPage();
        UpdateControllerHints();
    }

    private void OnExitClick(object? sender, RoutedEventArgs e) => Close();

    private void OnControllerDpadHintClick(object? sender, PointerPressedEventArgs e)
        => HandleHintNavigation();

    private void OnControllerAHintClick(object? sender, PointerPressedEventArgs e)
        => HandleHintButton(GamepadController.ButtonA);

    private void OnControllerXHintClick(object? sender, PointerPressedEventArgs e)
        => HandleHintButton(GamepadController.ButtonX);

    private void OnControllerYHintClick(object? sender, PointerPressedEventArgs e)
        => HandleHintButton(GamepadController.ButtonY);

    private void OnControllerBHintClick(object? sender, PointerPressedEventArgs e)
        => HandleHintButton(GamepadController.ButtonB);

    private void OnControllerSelectHintClick(object? sender, PointerPressedEventArgs e)
        => HandleHintButton(GamepadController.ButtonSelect);

    private void OnControllerStartHintClick(object? sender, PointerPressedEventArgs e)
        => HandleHintButton(GamepadController.ButtonStart);

    private void HandleHintNavigation()
    {
        if (_keyboardOverlay is not null)
        {
            _keyboardOverlay.MoveSelectionByDirection(0, 1);
        }
        else if (ActiveGamepadDialog is IGamepadNavigableDialog dialog)
        {
            dialog.MoveSelectionByDirection(0, 1);
        }
        else if (_gameDetailsOverlay is not null)
        {
            if (_gameDetailsOverlay.IsTabSelecting)
            {
                _gameDetailsOverlay.MoveTabSelectionByDirection(0, 1);
            }
            else if (_gameDetailsOverlay.IsPerGameSettingsTabActive)
            {
                _gameDetailsOverlay.MovePerGameSettingsSelection(0, 1);
            }
            else
            {
                MoveFocusWithinPage(0, 1);
            }
        }
        else if (PageHost.Content is XemuLibraryView library)
        {
            library.MoveSelectionByDirection(0, 1);
        }
        else if (PageHost.Content is XemuDashboardView dashboard)
        {
            dashboard.MoveSelectionByDirection(0, 1);
        }
        else if (PageHost.Content is BigScreenSettingsPage settingsPage)
        {
            settingsPage.MoveSelectionByDirection(0, 1);
        }
        else if (PageHost.Content is BigScreenSystemSettingsPage systemSettingsPage)
        {
            systemSettingsPage.MoveSelectionByDirection(0, 1);
        }
        else if (PageHost.Content is BigScreenSettingsMenuPage settingsMenuPage)
        {
            settingsMenuPage.MoveSelection(1);
        }
        else
        {
            MoveFocusWithinPage(0, 1);
        }

        UpdateControllerHints();
    }

    private void HandleHintButton(ushort button)
    {
        if (_keyboardOverlay is not null)
        {
            if (button == GamepadController.ButtonA)
            {
                _keyboardOverlay.ActivateSelectedKey();
            }
            else if (button == GamepadController.ButtonY)
            {
                _keyboardOverlay.DeletePreviousCharacter();
            }
            else if (button == GamepadController.ButtonX)
            {
                _keyboardOverlay.Confirm();
            }
            else if (button == GamepadController.ButtonStart)
            {
                _keyboardOverlay.ToggleCapsLock();
            }
            else if (button == GamepadController.ButtonB)
            {
                _keyboardOverlay.Cancel();
            }

            return;
        }

        if (ActiveGamepadDialog is IGamepadNavigableDialog dialog)
        {
            if (button == GamepadController.ButtonA)
            {
                dialog.ActivateSelected();
            }
            else if (button == GamepadController.ButtonB)
            {
                dialog.Cancel();
            }

            UpdateControllerHints();
            return;
        }

        if (_isStarting)
        {
            if (button == GamepadController.ButtonB)
            {
                Close();
            }

            return;
        }

        if (_gameDetailsOverlay is not null)
        {
            if (button == GamepadController.ButtonA)
            {
                if (_gameDetailsOverlay.IsTabSelecting)
                {
                    _gameDetailsOverlay.ActivateSelectedTab();
                }
                else if (_gameDetailsOverlay.IsPerGameSettingsTabActive)
                {
                    _gameDetailsOverlay.ActivatePerGameSettingsSelection();
                }
                else
                {
                    ActivateFocusedControl();
                }
            }
            else if (button == GamepadController.ButtonX)
            {
                _ = _gameDetailsOverlay.HandleXAsync();
            }
            else if (button == GamepadController.ButtonY)
            {
                _ = _gameDetailsOverlay.HandleYAsync();
            }
            else if (button == GamepadController.ButtonB)
            {
                if (!_gameDetailsOverlay.IsPerGameSettingsTabActive
                    || !_gameDetailsOverlay.HandlePerGameSettingsBack())
                {
                    _gameDetailsOverlay.HandleBack();
                }
            }
            else if (button == GamepadController.ButtonStart)
            {
                ShowSettings();
            }

            UpdateControllerHints();
            return;
        }

        XemuLibraryView? library = PageHost.Content as XemuLibraryView;
        XemuDashboardView? dashboard = PageHost.Content as XemuDashboardView;
        XemuGameInfoPage? gameInfo = PageHost.Content as XemuGameInfoPage;
        BigScreenSettingsPage? settingsPage = PageHost.Content as BigScreenSettingsPage;
        BigScreenSystemSettingsPage? systemSettingsPage = PageHost.Content as BigScreenSystemSettingsPage;
        BigScreenSettingsMenuPage? settingsMenuPage = PageHost.Content as BigScreenSettingsMenuPage;

        if (button == GamepadController.ButtonA)
        {
            if (library is not null)
            {
                if (library.IsGameSelectionFocused)
                {
                    _ = library.LaunchCurrentGameAsync();
                }
                else
                {
                    ActivateFocusedControl();
                }
            }
            else if (dashboard is not null)
            {
                _ = dashboard.ActivateCurrentSelectionAsync();
            }
            else if (settingsPage is not null)
            {
                settingsPage.ActivateSelected();
            }
            else if (systemSettingsPage is not null)
            {
                systemSettingsPage.ActivateSelected();
            }
            else if (settingsMenuPage is not null)
            {
                settingsMenuPage.ActivateSelected();
            }
            else
            {
                ActivateFocusedControl();
            }
        }
        else if (button == GamepadController.ButtonX)
        {
            if (library is not null)
            {
                library.CycleBigScreenSort();
            }
            else if (settingsPage is not null)
            {
                _ = settingsPage.SaveXemuSettingsAsync();
            }
            else
            {
                dashboard?.OpenCurrentGameSettings();
                gameInfo?.OpenCurrentGameSettings();
            }
        }
        else if (button == GamepadController.ButtonY)
        {
            if (library?.CurrentGame is GameEntry selectedGame)
            {
                ShowGameInfo(selectedGame);
            }
            else if (settingsPage is not null)
            {
                _ = settingsPage.RestoreXemuDefaultsAsync();
            }
            else if (gameInfo is not null)
            {
                gameInfo.OpenGameFolder();
            }
            else
            {
                dashboard?.OpenCurrentGameInfo();
            }
        }
        else if (button == GamepadController.ButtonSelect && library is not null)
        {
            _ = library.ToggleBigScreenViewAsync();
        }
        else if (button == GamepadController.ButtonStart)
        {
            ShowSettings();
        }
        else if (button == GamepadController.ButtonB)
        {
            if (systemSettingsPage is not null && systemSettingsPage.HandleBack())
            {
                UpdateControllerHints();
                return;
            }

            if (settingsPage is not null && settingsPage.HandleBack())
            {
                UpdateControllerHints();
                return;
            }

            ReturnFromCurrentPage();
        }

        UpdateControllerHints();
    }

    private void ReturnFromCurrentPage()
    {
        if (_gameDetailsOverlay is not null)
        {
            _gameDetailsOverlay.HandleBack();
        }
        else if (_returnPage is Control previousPage)
        {
            _returnPage = null;
            NavigationBar.IsVisible = previousPage is not XemuDashboardView;
            PageHost.Content = previousPage;
            if (previousPage is XemuDashboardView dashboard)
            {
                dashboard.RefreshDisplaySettings();
                _ = dashboard.RefreshRecentGamesAsync();
                dashboard.FocusSelectedGame();
            }
            else if (previousPage is XemuLibraryView library)
            {
                library.RefreshDisplaySettings();
            }
        }
        else if (PageHost.Content is XemuGameInfoPage)
        {
            ShowLibrary();
        }
        else if (PageHost.Content is XemuLibraryView)
        {
            ShowDashboard();
        }
        else if (PageHost.Content is not XemuDashboardView)
        {
            ShowDashboard();
        }

        UpdateControllerHints();
    }

    private void OpenGamepadKeyboard(TextBox textBox)
    {
        if (_isStarting || _keyboardOverlay is not null || textBox.IsReadOnly)
        {
            return;
        }

        _gameDetailsOverlay?.PrepareGameInfoTextForKeyboard(textBox);
        _keyboardOverlay = new GamepadKeyboardOverlay(textBox);
        _keyboardOverlay.Finished += OnKeyboardFinished;
        KeyboardOverlayHost.Content = _keyboardOverlay;
        KeyboardOverlayHost.IsVisible = true;
        UpdateControllerHints();
        UpdateControllerHints();
    }

    private void OnKeyboardFinished(TextBox target, bool accepted)
    {
        if (_keyboardOverlay is not null)
        {
            _keyboardOverlay.Finished -= OnKeyboardFinished;
        }

        _keyboardOverlay = null;
        KeyboardOverlayHost.IsVisible = false;
        KeyboardOverlayHost.Content = null;
        target.Focus();
        UpdateControllerHints();
    }

    private void UpdateControllerHints()
    {
        if (ActiveGamepadDialog is IGamepadNavigableDialog dialog)
        {
            UpdateGamepadDialogControllerHints(dialog);
            return;
        }

        if (_gameDetailsOverlay is not null)
        {
            UpdateGameDetailsControllerHints();
            return;
        }

        Control? page = PageHost.Content as Control;
        bool isDashboard = page is XemuDashboardView;
        BigScreenSettingsPage? settingsPage = page as BigScreenSettingsPage;
        BigScreenSystemSettingsPage? systemSettingsPage = page as BigScreenSystemSettingsPage;
        BigScreenSettingsMenuPage? settingsMenuPage = page as BigScreenSettingsMenuPage;
        bool isFileBrowserOpen = settingsPage?.IsFileBrowserOpen == true;
        bool isSettingsEditorOpen = settingsPage?.IsEditing == true;

        NavigationBar.IsVisible = false;
        ControllerHintsBar.IsVisible = !_isStarting && _keyboardOverlay is null;
        _dashboardView?.SetControllerHintsOverlayVisible(ControllerHintsBar.IsVisible && isDashboard);
        bool supportsGameActions = page is XemuLibraryView or XemuDashboardView or XemuGameInfoPage
            or BigScreenSettingsPage or XemuPerGameSettingsPage;
        ControllerXHint.IsVisible = supportsGameActions && !isFileBrowserOpen;
        ControllerYHint.IsVisible = supportsGameActions && !isFileBrowserOpen;
        ControllerSelectHint.IsVisible = page is XemuLibraryView;
        ControllerBHint.IsVisible = !isDashboard;
        ControllerStartHint.IsVisible = page is not BigScreenSettingsPage
                                        && page is not BigScreenSystemSettingsPage
                                        && page is not BigScreenSettingsMenuPage
                                        && !isFileBrowserOpen;
        ControllerDpadAction.Text = isFileBrowserOpen
            ? "Browse"
            : systemSettingsPage?.SelectedIndex == 0
                ? "Adjust zoom"
                : settingsPage?.IsThemeSelected == true
                    ? "Change theme"
                    : settingsPage?.IsZoomSelected == true
                        ? "Adjust UI zoom"
                        : isSettingsEditorOpen
                            ? "Change option"
                            : "Navigate";

        ControllerAAction.Text = page switch
        {
            XemuDashboardView => "Launch / Select",
            XemuLibraryView => "Launch",
            XemuGameInfoPage => "Launch / Select",
            BigScreenSettingsPage when isFileBrowserOpen => "Open / Select",
            BigScreenSettingsPage when settingsPage?.IsThemeSelected == true
                => settingsPage.IsThemeDropdownOpen ? "Close theme list" : "Open theme list",
            BigScreenSettingsPage when settingsPage?.IsZoomSelected == true => "Zoom +5%",
            BigScreenSettingsPage when isSettingsEditorOpen => "Confirm",
            BigScreenSettingsPage when settingsPage?.IsPathSelected == true => "Browse",
            BigScreenSettingsPage when settingsPage?.IsTextSelected == true => "Edit Text",
            BigScreenSettingsPage => "Activate / Toggle",
            BigScreenSystemSettingsPage => systemSettingsPage!.SelectedIndex switch
            {
                0 => "Zoom +5%",
                1 => "Toggle Startup",
                _ => systemSettingsPage.IsThemeDropdownOpen ? "Close theme list" : "Open theme list"
            },
            BigScreenSettingsMenuPage => "Open Settings",
            _ => "Select / Toggle"
        };
        ControllerXAction.Text = page switch
        {
            XemuLibraryView => "Sort",
            BigScreenSettingsPage => "Save",
            XemuPerGameSettingsPage => "Save",
            _ => "Game Settings"
        };
        ControllerYAction.Text = page switch
        {
            XemuLibraryView => "Details",
            XemuDashboardView => "Game Info",
            XemuGameInfoPage => "Open Folder",
            BigScreenSettingsPage => "Xemu Defaults",
            XemuPerGameSettingsPage => "Reset to Global",
            _ => "Details"
        };
        ControllerSelectAction.Text = "Change View";
        ControllerBAction.Text = isFileBrowserOpen
            ? "Back / Cancel"
            : systemSettingsPage?.IsThemeDropdownOpen == true
                ? "Close theme list"
                : settingsPage?.IsThemeSelected == true
                    ? settingsPage.IsThemeDropdownOpen ? "Close theme list" : "Back to settings"
                    : isSettingsEditorOpen
                        ? "Cancel"
                        : page is XemuLibraryView
                            ? "Dashboard"
                            : "Back";
    }

    private void UpdateGamepadDialogControllerHints(IGamepadNavigableDialog dialog)
    {
        NavigationBar.IsVisible = false;
        ControllerHintsBar.IsVisible = !_isStarting && _keyboardOverlay is null;
        _dashboardView?.SetControllerHintsOverlayVisible(false);
        ControllerDpadHint.IsVisible = true;
        ControllerAHint.IsVisible = true;
        ControllerXHint.IsVisible = false;
        ControllerYHint.IsVisible = false;
        ControllerBHint.IsVisible = true;
        ControllerSelectHint.IsVisible = false;
        ControllerStartHint.IsVisible = false;
        ControllerDpadAction.Text = "Choose action";
        ControllerAAction.Text = dialog.ActivateActionText;
        ControllerBAction.Text = "Cancel";
    }

    private void UpdateGameDetailsControllerHints()
    {
        bool selectingTab = _gameDetailsOverlay!.IsTabSelecting;
        bool gameInfoActive = _gameDetailsOverlay.IsGameInfoTabActive;
        bool settingsActive = _gameDetailsOverlay.IsPerGameSettingsTabActive;
        bool fileBrowserOpen = settingsActive && _gameDetailsOverlay.IsPerGameSettingsFileBrowserOpen;
        bool settingsEditing = settingsActive && _gameDetailsOverlay.IsPerGameSettingsEditing;
        bool resetConfirmationOpen = settingsActive && _gameDetailsOverlay.IsPerGameSettingsConfirmationOpen;
        bool textBoxFocused = GetFocusablePageControls()
            .FirstOrDefault(control => control.IsFocused) is TextBox { IsReadOnly: false };

        NavigationBar.IsVisible = false;
        ControllerHintsBar.IsVisible = !_isStarting && _keyboardOverlay is null;
        _dashboardView?.SetControllerHintsOverlayVisible(false);
        ControllerXHint.IsVisible = !selectingTab && !fileBrowserOpen && !resetConfirmationOpen;
        ControllerYHint.IsVisible = !selectingTab && !fileBrowserOpen && !resetConfirmationOpen;
        ControllerSelectHint.IsVisible = false;
        ControllerBHint.IsVisible = true;
        ControllerStartHint.IsVisible = !fileBrowserOpen && !resetConfirmationOpen;
        ControllerDpadAction.Text = selectingTab
            ? "Choose tab"
            : fileBrowserOpen
                ? "Browse"
                : resetConfirmationOpen
                    ? "Choose action"
                    : settingsActive
                        ? settingsEditing ? "Change option" : "Choose setting"
                        : "Navigate";
        ControllerAAction.Text = selectingTab
            ? "Open tab"
            : fileBrowserOpen
                ? "Open / Select"
                : resetConfirmationOpen
                    ? _gameDetailsOverlay.IsPerGameSettingsConfirmSelected
                        ? "Confirm reset"
                        : "Cancel"
                    : settingsActive
                        ? _gameDetailsOverlay.IsPerGameSettingsResetDefaultsSelected
                            ? "Reset Xemu Defaults"
                            : _gameDetailsOverlay.IsPerGameSettingsTextSelected
                                ? "Edit Text"
                                : _gameDetailsOverlay.IsPerGameSettingsPathSelected
                                    ? "Browse"
                                    : settingsEditing
                                        ? "Confirm"
                                        : "Edit setting"
                        : textBoxFocused
                            ? "Edit Text"
                            : "Select / Toggle";
        ControllerXAction.Text = gameInfoActive ? "Launch" : "Save";
        ControllerYAction.Text = selectingTab
            ? ""
            : fileBrowserOpen || resetConfirmationOpen
                ? ""
                : gameInfoActive
                    ? "Open Folder"
                    : "Reset to Global";
        ControllerBAction.Text = fileBrowserOpen
            ? "Back / Cancel"
            : resetConfirmationOpen
                ? "Cancel"
                : settingsEditing
                    ? "Cancel"
                    : selectingTab
                        ? "Close"
                        : "Tabs";
    }

    private void DismissKeyboard() => _keyboardOverlay?.Cancel();

    protected override void OnClosed(EventArgs e)
    {
        _gamepadTimer.Stop();
        _startupOverlayTimer.Stop();
        base.OnClosed(e);
    }
}