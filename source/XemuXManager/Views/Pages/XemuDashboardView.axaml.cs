using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using XemuXManager.Logging;
using XemuXManager.Services;
using XemuXManager.ViewModels.Pages;
using XemuXManager.Xemu;

namespace XemuXManager.Views.Pages;

public partial class XemuDashboardView : UserControl
{
    private readonly XemuBackend _backend;
    private readonly XemuDashboardPageViewModel _viewModel;
    private readonly SemaphoreSlim _recentGamesLoadLock = new SemaphoreSlim(1, 1);
    private readonly bool _isBigScreen;
    private readonly XemuLibraryDisplaySettings? _displaySettings;
    private readonly Button[] _dashboardActionButtons;
    private Bitmap? _backCoverBitmap;
    private string? _backCoverPath;
    private int _backCoverRequestVersion;
    private bool _dashboardActionsSelected;
    private int _selectedDashboardAction;

    public XemuDashboardView()
        : this(false)
    {
    }

    public XemuDashboardView(bool isBigScreen)
    {
        InitializeComponent();
        _backend = App.Services.GetRequiredService<XemuBackend>();
        _viewModel = App.Services.GetRequiredService<XemuDashboardPageViewModel>();
        _isBigScreen = isBigScreen;
        _displaySettings = isBigScreen
            ? App.Services.GetRequiredService<XemuLibraryDisplaySettings>()
            : null;
        if (_displaySettings != null)
        {
            AttachedToVisualTree += OnAttachedToVisualTree;
            DetachedFromVisualTree += OnDetachedFromVisualTree;
        }

        DesktopDashboard.IsVisible = !isBigScreen;
        BigScreenDashboard.IsVisible = isBigScreen;
        RecentGamesList.ItemsSource = _viewModel.RecentGames;
        BigScreenRecentGamesList.ItemsSource = _viewModel.RecentGames;
        _dashboardActionButtons = new[]
        {
            LibraryActionButton, SettingsActionButton, QuitActionButton
        };
        InitializationTask = LoadRecentGamesAsync(false);
    }

    public Task InitializationTask { get; }

    public event Action? SettingsRequested;

    public event Action? QuitRequested;

    public void FocusSelectedGame()
    {
        ListBox recentGamesList = ActiveRecentGamesList;
        if (_isBigScreen && recentGamesList.ItemCount == 0)
        {
            _dashboardActionsSelected = true;
            FocusDashboardAction();
            return;
        }

        _dashboardActionsSelected = false;
        if (recentGamesList.ItemCount > 0)
        {
            recentGamesList.SelectedIndex = Math.Max(0, recentGamesList.SelectedIndex);
            UpdateDashboardSelectionVisuals();
            recentGamesList.Focus();
        }
    }

    public void MoveSelectionByDirection(int horizontal, int vertical)
    {
        if (_isBigScreen)
        {
            if (vertical > 0 && !_dashboardActionsSelected)
            {
                _dashboardActionsSelected = true;
                FocusDashboardAction();
            }
            else if (vertical < 0 && _dashboardActionsSelected)
            {
                FocusSelectedGame();
            }

            if (horizontal != 0)
            {
                if (_dashboardActionsSelected)
                {
                    _selectedDashboardAction = Math.Clamp(
                        _selectedDashboardAction + horizontal,
                        0,
                        _dashboardActionButtons.Length - 1);
                    FocusDashboardAction();
                }
                else
                {
                    MoveGameSelection(horizontal);
                }
            }

            return;
        }

        MoveGameSelection(vertical != 0 ? vertical : horizontal);
    }

    public void RefreshDisplaySettings() => ApplyBigScreenZoom();

    public Task RefreshRecentGamesAsync() => LoadRecentGamesAsync(true);

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_displaySettings == null)
        {
            return;
        }

        _displaySettings.ZoomLevelChanged += OnDisplaySettingsZoomLevelChanged;
        ApplyBigScreenZoom();
    }

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_displaySettings != null)
        {
            _displaySettings.ZoomLevelChanged -= OnDisplaySettingsZoomLevelChanged;
        }
    }

    private void OnDisplaySettingsZoomLevelChanged(object? sender, EventArgs e)
        => ApplyBigScreenZoom();

    public void SetControllerHintsOverlayVisible(bool isVisible)
    {
        if (_isBigScreen)
        {
            DashboardContentGrid.Margin = isVisible
                ? new Thickness(52, 36, 52, 84)
                : new Thickness(52, 36);
        }
    }

    private void MoveGameSelection(int offset)
    {
        ListBox recentGamesList = ActiveRecentGamesList;
        if (recentGamesList.ItemCount == 0 || offset == 0)
        {
            return;
        }

        int nextIndex = recentGamesList.SelectedIndex < 0
            ? 0
            : Math.Clamp(recentGamesList.SelectedIndex + offset, 0, recentGamesList.ItemCount - 1);
        recentGamesList.SelectedIndex = nextIndex;
        recentGamesList.Focus();
    }

    public Task LaunchCurrentGameAsync()
    {
        return ActiveRecentGamesList.SelectedItem is GameEntry game
            ? LaunchGameAsync(game)
            : Task.CompletedTask;
    }

    public Task ActivateCurrentSelectionAsync()
    {
        if (_isBigScreen && _dashboardActionsSelected)
        {
            switch (_selectedDashboardAction)
            {
                case 0:
                    OnLibraryClick(this, new RoutedEventArgs());
                    break;
                case 1:
                    SettingsRequested?.Invoke();
                    break;
                case 2:
                    QuitRequested?.Invoke();
                    break;
            }

            return Task.CompletedTask;
        }

        return LaunchCurrentGameAsync();
    }

    public void OpenCurrentGameSettings()
    {
        if ((!_isBigScreen || !_dashboardActionsSelected)
            && ActiveRecentGamesList.SelectedItem is GameEntry game)
        {
            App.Services.GetRequiredService<NavigationService>().NavigateToPerGameSettings(game);
        }
    }

    public void OpenCurrentGameInfo(bool focusRename = false)
    {
        if ((!_isBigScreen || !_dashboardActionsSelected)
            && ActiveRecentGamesList.SelectedItem is GameEntry game)
        {
            App.Services.GetRequiredService<NavigationService>().NavigateToGameInfo(game, focusRename);
        }
    }

    private async Task LoadRecentGamesAsync(bool refreshCachedGames)
    {
        await _recentGamesLoadLock.WaitAsync();
        try
        {
            SetStatusMessage("Loading recently played games...");
            try
            {
                if (_displaySettings != null)
                {
                    await _displaySettings.LoadAsync();
                }

                if (refreshCachedGames)
                {
                    await _viewModel.RefreshAsync();
                }
                else
                {
                    await _viewModel.LoadAsync();
                }

                SetStatusMessage(_viewModel.StatusMessage);
                bool hasGames = _viewModel.RecentGames.Count > 0;
                RecentGamesList.IsVisible = hasGames && !_isBigScreen;
                BigScreenRecentGamesList.IsVisible = hasGames && _isBigScreen;
                EmptyState.IsVisible = !hasGames && !_isBigScreen;
                BigScreenEmptyState.IsVisible = !hasGames && _isBigScreen;
                if (hasGames)
                {
                    ActiveRecentGamesList.SelectedIndex = 0;
                    FocusSelectedGame();
                }

                ApplyBigScreenZoom();
            }
            catch (Exception ex)
            {
                Logger.Error<XemuDashboardView>("Could not load recently played Xemu games.");
                Logger.LogExceptionDetails<XemuDashboardView>(ex);
                SetStatusMessage("Could not load recently played games.");
                EmptyStateMessage.Text = "Open the library to browse games or check your saved game folders.";
                EmptyState.IsVisible = !_isBigScreen;
                BigScreenEmptyState.IsVisible = _isBigScreen;
            }
        }
        finally
        {
            _recentGamesLoadLock.Release();
        }
    }

    private ListBox ActiveRecentGamesList
    {
        get
        {
            return _isBigScreen ? BigScreenRecentGamesList : RecentGamesList;
        }
    }

    private void FocusDashboardAction()
    {
        UpdateDashboardSelectionVisuals();
        _dashboardActionButtons[_selectedDashboardAction].Focus();
    }

    private void UpdateDashboardSelectionVisuals()
    {
        GameEntry? selectedGame = ActiveRecentGamesList.SelectedItem as GameEntry;
        foreach (GameEntry game in _viewModel.RecentGames)
        {
            game.IsSelected = !_dashboardActionsSelected && ReferenceEquals(game, selectedGame);
        }

        for (int index = 0; index < _dashboardActionButtons.Length; index++)
        {
            Button button = _dashboardActionButtons[index];
            button.Classes.Remove("selected");
            if (_dashboardActionsSelected && index == _selectedDashboardAction)
            {
                button.Classes.Add("selected");
            }
        }
    }

    private void ApplyBigScreenZoom()
    {
        if (!_isBigScreen || _displaySettings == null)
        {
            return;
        }

        double zoom = _displaySettings.ZoomLevel;
        Dispatcher.UIThread.Post(() =>
        {
            BigScreenRecentGamesList.Height = XemuGameCardLayout.GetBigScreenListHeight(zoom);
            foreach (Border card in BigScreenRecentGamesList.GetVisualDescendants()
                         .OfType<Border>()
                         .Where(border => border.Tag is GameEntry))
            {
                ApplyBigScreenCardZoom(card, zoom);
            }
        });
    }

    private void OnBigScreenGameCardAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is Border card && _displaySettings != null)
        {
            ApplyBigScreenCardZoom(card, _displaySettings.ZoomLevel);
        }
    }

    private static void ApplyBigScreenCardZoom(Border card, double zoom)
        => XemuGameCardLayout.Apply(card, zoom);

    private async void OnRecentGameSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_isBigScreen || !ReferenceEquals(sender, BigScreenRecentGamesList))
        {
            return;
        }

        GameEntry? selectedGame = BigScreenRecentGamesList.SelectedItem as GameEntry;
        if (selectedGame != null)
        {
            _dashboardActionsSelected = false;
        }

        UpdateDashboardSelectionVisuals();

        if (selectedGame == null)
        {
            await SetBackCoverAsync(null);
            return;
        }

        await SetBackCoverAsync(selectedGame);
    }

    private async Task SetBackCoverAsync(GameEntry? game)
    {
        int requestVersion = Interlocked.Increment(ref _backCoverRequestVersion);
        string? path = game == null
            ? null
            : await XemuArtworkService.GetBackCoverPathAsync(game, XemuAppDataPaths.CoversDirectory);
        if (requestVersion != Volatile.Read(ref _backCoverRequestVersion)
            || string.Equals(path, _backCoverPath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Bitmap? bitmap = null;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            try
            {
                bitmap = new Bitmap(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Logger.Warning<XemuDashboardView>($"Could not display back-cover artwork for '{game?.Name}'.");
                Logger.LogExceptionDetails<XemuDashboardView>(ex);
            }
        }

        if (requestVersion != Volatile.Read(ref _backCoverRequestVersion))
        {
            bitmap?.Dispose();
            return;
        }

        _backCoverBitmap?.Dispose();
        _backCoverBitmap = bitmap;
        _backCoverPath = path;
        BackCoverBackground.Source = bitmap;
    }

    private void SetStatusMessage(string message) => StatusText.Text = message;

    private async void OnLaunchGameClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GameEntry game })
        {
            ActiveRecentGamesList.SelectedItem = game;
            await LaunchGameAsync(game);
        }
    }

    private async void OnRecentGameDoubleTapped(object? sender, TappedEventArgs e)
        => await LaunchCurrentGameAsync();

    private async void OnRecentGamesKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await LaunchCurrentGameAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.X)
        {
            OpenCurrentGameSettings();
            e.Handled = true;
        }
    }

    private void OnPerGameSettingsClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GameEntry game })
        {
            App.Services.GetRequiredService<NavigationService>().NavigateToPerGameSettings(game);
        }
    }

    private void OnLibraryClick(object? sender, RoutedEventArgs e)
        => App.Services.GetRequiredService<NavigationService>().NavigateToTag("XemuLibrary");

    private void OnSettingsClick(object? sender, RoutedEventArgs e)
        => SettingsRequested?.Invoke();

    private void OnQuitClick(object? sender, RoutedEventArgs e)
        => QuitRequested?.Invoke();

    private async Task LaunchGameAsync(GameEntry game)
    {
        try
        {
            if (!await _backend.IsInstalledAsync())
            {
                SetStatusMessage("Install Xemu from the library before launching a game.");
                return;
            }

            SetStatusMessage($"Launching {game.Name}...");
            await _backend.LaunchGameAsync(game);
            int currentIndex = _viewModel.RecentGames.IndexOf(game);
            if (currentIndex > 0)
            {
                _viewModel.RecentGames.Move(currentIndex, 0);
                ActiveRecentGamesList.SelectedIndex = 0;
            }

            SetStatusMessage($"Xemu launched for {game.Name}.");
        }
        catch (Exception ex)
        {
            Logger.Error<XemuDashboardView>($"Could not launch '{game.Name}' from the dashboard.");
            Logger.LogExceptionDetails<XemuDashboardView>(ex);
            SetStatusMessage($"Could not launch {game.Name}: {ex.Message}");
        }
    }
}