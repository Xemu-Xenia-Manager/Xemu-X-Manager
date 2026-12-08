using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using XemuXManager.Views.Dialogs;
using XemuXManager.Views.Pages;
using XemuXManager.Xemu;

namespace XemuXManager.BigScreen.Views;

public partial class BigScreenXemuGameDetailsOverlay : UserControl
{
    private XemuGameInfoPage? _gameInfoPage;
    private BigScreenSettingsPage? _perGameSettingsPage;

    public bool IsTabSelecting { get; private set; } = true;

    public bool IsGameInfoTabActive
    {
        get
        {
            return !IsTabSelecting && _selectedTabIndex == 0;
        }
    }

    public bool IsPerGameSettingsTabActive
    {
        get
        {
            return !IsTabSelecting && _selectedTabIndex == 1;
        }
    }

    public int SelectedTabIndex
    {
        get
        {
            return _selectedTabIndex;
        }
    }

    public IGamepadNavigableDialog? ActiveGamepadDialog
    {
        get
        {
            return _gameInfoPage?.ActiveGamepadDialog;
        }
    }

    private int _selectedTabIndex;

    public event Action? CloseRequested;
    public event Action<TextBox>? TextInputRequested;

    public BigScreenXemuGameDetailsOverlay()
    {
        InitializeComponent();
    }

    public BigScreenXemuGameDetailsOverlay(
        GameEntry game,
        Func<GameEntry, string, Task<bool>> renameGame,
        bool startOnPerGameSettings = false,
        bool openTabImmediately = false,
        bool focusRename = false)
        : this()
    {
        GameTitleText.Text = game.Name;
        _selectedTabIndex = startOnPerGameSettings ? 1 : 0;

        _gameInfoPage = new XemuGameInfoPage(
            game,
            () => CloseRequested?.Invoke(),
            renameGame,
            focusRename,
            () => SelectTab(1),
            false);
        _perGameSettingsPage = new BigScreenSettingsPage(game);
        _perGameSettingsPage.TextInputRequested += textBox => TextInputRequested?.Invoke(textBox);

        GameInfoHost.Content = _gameInfoPage;
        PerGameSettingsHost.Content = _perGameSettingsPage;
        if (openTabImmediately)
        {
            IsTabSelecting = false;
        }

        UpdateTabState();
        if (openTabImmediately)
        {
            FocusActiveTabContent();
        }
        else
        {
            Dispatcher.UIThread.Post(FocusSelectedTab, DispatcherPriority.Loaded);
        }
    }

    public void MoveTabSelectionByDirection(int horizontal, int vertical)
    {
        if (!IsTabSelecting || (horizontal == 0 && vertical == 0))
        {
            return;
        }

        int direction = vertical != 0 ? vertical : horizontal;
        _selectedTabIndex = direction > 0 ? 1 : 0;
        UpdateTabState();
        FocusSelectedTab();
    }

    public void ActivateSelectedTab()
    {
        if (!IsTabSelecting)
        {
            return;
        }

        IsTabSelecting = false;
        UpdateTabState();
        FocusActiveTabContent();
    }

    public bool HandleBack()
    {
        if (IsTabSelecting)
        {
            CloseRequested?.Invoke();
        }
        else
        {
            IsTabSelecting = true;
            UpdateTabState();
            Dispatcher.UIThread.Post(FocusSelectedTab, DispatcherPriority.Loaded);
        }

        return true;
    }

    public Task HandleXAsync()
    {
        if (IsTabSelecting || IsPerGameSettingsFileBrowserOpen || IsPerGameSettingsConfirmationOpen)
        {
            return Task.CompletedTask;
        }

        return IsGameInfoTabActive
            ? _gameInfoPage?.LaunchCurrentGameAsync() ?? Task.CompletedTask
            : _perGameSettingsPage?.SaveXemuSettingsAsync() ?? Task.CompletedTask;
    }

    public Task HandleYAsync()
    {
        if (IsTabSelecting || IsPerGameSettingsFileBrowserOpen || IsPerGameSettingsConfirmationOpen)
        {
            return Task.CompletedTask;
        }

        if (IsGameInfoTabActive)
        {
            _gameInfoPage?.OpenGameFolder();
            return Task.CompletedTask;
        }

        return _perGameSettingsPage?.ResetToGlobalAsync() ?? Task.CompletedTask;
    }

    public void MovePerGameSettingsSelection(int horizontal, int vertical)
        => _perGameSettingsPage?.MoveSelectionByDirection(horizontal, vertical);

    public void ActivatePerGameSettingsSelection()
        => _perGameSettingsPage?.ActivateSelected();

    public void ScrollGameInfoByRightThumb(short axis)
        => _gameInfoPage?.ScrollByRightThumb(axis);

    public bool PrepareGameInfoTextForKeyboard(TextBox textBox)
        => _gameInfoPage?.PrepareGameInfoTextForKeyboard(textBox) == true;

    public bool HandlePerGameSettingsBack()
        => _perGameSettingsPage?.HandleBack() == true;

    public bool IsPerGameSettingsFileBrowserOpen
    {
        get
        {
            return _perGameSettingsPage?.IsFileBrowserOpen == true;
        }
    }

    public bool IsPerGameSettingsEditing
    {
        get
        {
            return _perGameSettingsPage?.IsEditing == true;
        }
    }

    public bool IsPerGameSettingsConfirmationOpen
    {
        get
        {
            return _perGameSettingsPage?.IsResetDefaultsConfirmationOpen == true;
        }
    }

    public bool IsPerGameSettingsConfirmSelected
    {
        get
        {
            return _perGameSettingsPage?.IsResetDefaultsConfirmSelected == true;
        }
    }

    public bool IsPerGameSettingsResetDefaultsSelected
    {
        get
        {
            return _perGameSettingsPage?.IsResetDefaultsSelected == true;
        }
    }

    public bool IsPerGameSettingsTextSelected
    {
        get
        {
            return _perGameSettingsPage?.IsTextSelected == true;
        }
    }

    public bool IsPerGameSettingsPathSelected
    {
        get
        {
            return _perGameSettingsPage?.IsPathSelected == true;
        }
    }

    private void SelectTab(int index)
    {
        _selectedTabIndex = index;
        IsTabSelecting = false;
        UpdateTabState();
        FocusActiveTabContent();
    }

    private void UpdateTabState()
    {
        GameInfoTabButton.Classes.Remove("selected");
        PerGameSettingsTabButton.Classes.Remove("selected");
        GameInfoTabButton.Classes.Remove("active");
        PerGameSettingsTabButton.Classes.Remove("active");
        if (IsTabSelecting)
        {
            (_selectedTabIndex == 0 ? GameInfoTabButton : PerGameSettingsTabButton)
                .Classes.Add("selected");
        }
        else
        {
            (_selectedTabIndex == 0 ? GameInfoTabButton : PerGameSettingsTabButton)
                .Classes.Add("active");
        }

        GameInfoTabButton.Focusable = IsTabSelecting;
        PerGameSettingsTabButton.Focusable = IsTabSelecting;
        CloseButton.Focusable = false;
        TabSelectionInstructions.IsVisible = IsTabSelecting;
        TabSelectionMessage.IsVisible = IsTabSelecting;
        GameInfoHost.IsVisible = !IsTabSelecting && _selectedTabIndex == 0;
        PerGameSettingsHost.IsVisible = !IsTabSelecting && _selectedTabIndex == 1;
    }

    private void FocusActiveTabContent()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (IsGameInfoTabActive)
            {
                _gameInfoPage?.FocusLaunchButton();
            }
            else if (IsPerGameSettingsTabActive)
            {
                _perGameSettingsPage?.FocusFirstSetting();
            }
        }, DispatcherPriority.Loaded);
    }

    private void FocusSelectedTab()
    {
        if (_selectedTabIndex == 0)
        {
            GameInfoTabButton.Focus();
        }
        else
        {
            PerGameSettingsTabButton.Focus();
        }
    }

    private void OnGameInfoTabClick(object? sender, RoutedEventArgs e) => SelectTab(0);

    private void OnPerGameSettingsTabClick(object? sender, RoutedEventArgs e) => SelectTab(1);

    private void OnCloseClick(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();
}