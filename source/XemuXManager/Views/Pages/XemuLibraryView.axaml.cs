using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using XemuXManager.Services;
using XemuXManager.Logging;
using XemuXManager.Xemu;
using XemuXManager.ViewModels.Pages;
using XemuXManager.Views.Dialogs;

namespace XemuXManager.Views.Pages;

public partial class XemuLibraryView : UserControl
{
    private static readonly FuncTemplate<Panel?> GridItemsPanel = new FuncTemplate<Panel?>(() => new WrapPanel
    {
        Orientation = Orientation.Horizontal,
        ItemWidth = 190,
        ItemHeight = 285
    });

    private static readonly FuncTemplate<Panel?> CarouselItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel
    {
        Orientation = Orientation.Horizontal,
        Spacing = 12
    });

    private readonly XemuBackend _backend;
    private readonly XemuLibraryDisplaySettings _displaySettings;
    private readonly XemuMetadata _metadata = new XemuMetadata();
    private readonly List<string> _folders = new List<string>();
    private readonly List<GameEntry> _allGames = new List<GameEntry>();
    private readonly HashSet<string> _excludedGamePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _artworkAttempts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _libraryStateSaveLock = new SemaphoreSlim(1, 1);
    private GameEntry? _selectionAnchor;
    private readonly bool _isBigScreen;
    private bool _isGridView;
    private bool _isCarouselView;
    private bool _loadingLibraryState = true;
    private bool _refreshingDisplaySettings;
    private int _zoomSaveGeneration;
    private int _backCoverRequestVersion;
    private double? _libraryStateZoom;
    private Bitmap? _backCoverBitmap;
    private string? _backCoverPath;
    private string? _libraryStateLoadWarning;

    private Dictionary<string, XemuLibraryPageViewModel.SavedGameInfo> _savedGameInfo =
        new Dictionary<string, XemuLibraryPageViewModel.SavedGameInfo>(StringComparer.OrdinalIgnoreCase);

    private string? _gameInfoLoadWarning;

    public ObservableCollection<GameEntry> Games { get; } = new ObservableCollection<GameEntry>();

    public IGamepadNavigableDialog? ActiveGamepadDialog { get; private set; }

    public XemuLibraryView()
        : this(false)
    {
    }

    public XemuLibraryView(bool isBigScreen)
    {
        InitializeComponent();
        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
        _isBigScreen = isBigScreen;
        _backend = App.Services.GetRequiredService<XemuBackend>();
        _displaySettings = App.Services.GetRequiredService<XemuLibraryDisplaySettings>();
        _metadata.Initialize(XemuAppDataPaths.CoversDirectory);
        GameList.ItemsSource = Games;
        GameGrid.ItemsSource = Games;
        if (_isBigScreen)
        {
            LibraryRoot.Classes.Add("big-screen");
            LibraryContent.Margin = new Thickness(44, 28, 44, 68);
            _isCarouselView = true;
            SearchToolbar.IsVisible = false;
            LibraryManagementToolbar.IsVisible = false;
            LibraryFooter.IsVisible = false;
            BigScreenViewToggleButton.IsVisible = true;
            GameList.SelectionMode = SelectionMode.Single;
            BigScreenLibraryHeader.IsVisible = true;
            LibraryBackCoverBackground.IsVisible = true;
            LibraryBackdropTint.IsVisible = true;
            LibraryBackdropGradient.IsVisible = true;
            LibraryRoot.AddHandler(
                ContextRequestedEvent,
                OnLibraryContextRequested,
                RoutingStrategies.Tunnel);
        }
        else
        {
            BigScreenViewToggleButton.IsVisible = false;
        }

        UpdateViewMode();
        SortCombo.SelectedIndex = 0;
        _ = InitializeAsync();
    }

    private async void OnViewToggleClick(object? sender, RoutedEventArgs e) => await ToggleViewAsync();

    public Task ToggleBigScreenViewAsync() => _isBigScreen ? ToggleViewAsync() : Task.CompletedTask;

    private async Task ToggleViewAsync()
    {
        if (_isBigScreen)
        {
            if (_isCarouselView)
            {
                _isCarouselView = false;
                _isGridView = true;
            }
            else if (_isGridView)
            {
                _isGridView = false;
            }
            else
            {
                _isCarouselView = true;
            }
        }
        else
        {
            if (_isCarouselView)
            {
                _isCarouselView = false;
            }
            else if (_isGridView)
            {
                _isGridView = false;
                _isCarouselView = true;
            }
            else
            {
                _isGridView = true;
            }
        }

        UpdateViewMode();
        ApplyGridZoom();
        if (_isGridView || _isCarouselView)
        {
            GameGridScroll.Focus();
            _ = DownloadMissingGridArtworkAsync();
        }
        else
        {
            GameList.Focus();
        }

        await SaveLibraryStateWithErrorHandlingAsync();
    }

    public GameEntry? CurrentGame
    {
        get
        {
            return GameList.SelectedItem as GameEntry;
        }
    }

    public void CycleBigScreenSort()
    {
        if (!_isBigScreen)
        {
            return;
        }

        string? currentSort = (SortCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        string nextSort = currentSort switch
        {
            "name_asc" => "lastPlayed_desc",
            "lastPlayed_desc" => "timePlayed_desc",
            _ => "name_asc"
        };
        ComboBoxItem? nextItem = SortCombo.Items
            .OfType<ComboBoxItem>()
            .FirstOrDefault(item => item.Tag?.ToString() == nextSort);
        if (nextItem != null)
        {
            SortCombo.SelectedItem = nextItem;
        }
    }

    private void UpdateViewMode()
    {
        bool showCards = _isGridView || _isCarouselView;
        GameList.IsVisible = !showCards;
        GameGridScroll.IsVisible = showCards;
        if (_isCarouselView)
        {
            GameGrid.ItemsPanel = CarouselItemsPanel;
            GameGridScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            GameGridScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            SetViewToggleIcon(false, false, true);
        }
        else if (_isGridView)
        {
            GameGrid.ItemsPanel = GridItemsPanel;
            GameGridScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            GameGridScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            SetViewToggleIcon(true, false, false);
        }
        else
        {
            GameGridScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            GameGridScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            SetViewToggleIcon(false, true, false);
        }

        if (_isBigScreen)
        {
            string currentView = _isCarouselView ? "Carousel" : _isGridView ? "Grid" : "List";
            ToolTip.SetTip(BigScreenViewToggleButton, $"View: {currentView}");
        }

        ScheduleGridZoom();
    }

    private void SetViewToggleIcon(bool grid, bool list, bool carousel)
    {
        string tooltip = grid ? "Grid View" : list ? "List View" : "Carousel View";
        GridViewIcon.IsVisible = grid;
        ListViewIcon.IsVisible = list;
        CarouselViewIcon.IsVisible = carousel;
        BigScreenGridViewIcon.IsVisible = grid;
        BigScreenListViewIcon.IsVisible = list;
        BigScreenCarouselViewIcon.IsVisible = carousel;
        ToolTip.SetTip(ViewToggleButton, tooltip);
    }

    private void OnLibraryContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (_isBigScreen)
        {
            e.Handled = true;
        }
    }

    private void OnZoomChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        ApplyGridZoom();
        ScheduleGridZoom();
        if (!_loadingLibraryState && !_refreshingDisplaySettings)
        {
            _displaySettings.SetZoomLevel(ZoomSlider.Value);
            ScheduleZoomSave();
        }
    }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        _displaySettings.ZoomLevelChanged += OnDisplaySettingsZoomLevelChanged;
        RefreshDisplaySettings();
    }

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
        => _displaySettings.ZoomLevelChanged -= OnDisplaySettingsZoomLevelChanged;

    private void OnDisplaySettingsZoomLevelChanged(object? sender, EventArgs e)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(RefreshDisplaySettings);
            return;
        }

        if (ZoomSlider.Value != _displaySettings.ZoomLevel)
        {
            RefreshDisplaySettings();
        }
    }

    public void RefreshDisplaySettings()
    {
        _refreshingDisplaySettings = true;
        ZoomSlider.Value = _displaySettings.ZoomLevel;
        _refreshingDisplaySettings = false;
        ApplyGridZoom();
        ScheduleGridZoom();
    }

    private void ScheduleZoomSave()
    {
        int generation = Interlocked.Increment(ref _zoomSaveGeneration);
        _ = SaveZoomAfterDelayAsync(generation);
    }

    private async Task SaveZoomAfterDelayAsync(int generation)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(300));
        if (generation == Volatile.Read(ref _zoomSaveGeneration))
        {
            try
            {
                await _displaySettings.SaveAsync();
            }
            catch (Exception ex)
            {
                ShowError("Could not save the Xemu library UI zoom.", ex);
            }
        }
    }

    private void ApplyGridZoom()
    {
        if (GameGrid == null || ZoomSlider == null)
        {
            return;
        }

        double scale = ZoomSlider.Value;
        WrapPanel? wrapPanel = GameGrid.GetVisualDescendants().OfType<WrapPanel>().FirstOrDefault();
        if (wrapPanel != null)
        {
            wrapPanel.ItemWidth = 190 * scale;
            wrapPanel.ItemHeight = 285 * scale;
        }

        foreach (Border card in GameGrid.GetVisualDescendants().OfType<Border>()
                     .Where(border => border.Tag is GameEntry))
        {
            ApplyGameCardZoom(card, scale);
        }
    }

    private void OnGameCardAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is Border card)
        {
            ApplyGameCardZoom(card, ZoomSlider.Value);
        }
    }

    private static void ApplyGameCardZoom(Border card, double scale)
        => XemuGameCardLayout.Apply(card, scale);

    private void ScheduleGridZoom()
        => Dispatcher.UIThread.Post(ApplyGridZoom, DispatcherPriority.Loaded);

    private async Task SaveLibraryStateWithErrorHandlingAsync()
    {
        try
        {
            await SaveLibraryStateAsync();
        }
        catch (Exception ex)
        {
            ShowError("Could not save Xemu library view settings.", ex);
        }
    }

    private void OnGridGameTapped(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border { Tag: GameEntry game })
        {
            return;
        }

        int clickedIndex = Games.IndexOf(game);
        if (clickedIndex < 0 || GameList.SelectedItems == null)
        {
            return;
        }

        bool controlPressed = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        bool shiftPressed = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (_isBigScreen)
        {
            SelectSingleGame(game);
        }
        else if (shiftPressed && _selectionAnchor is GameEntry anchor)
        {
            int anchorIndex = Games.IndexOf(anchor);
            if (anchorIndex >= 0)
            {
                if (!controlPressed)
                {
                    GameList.SelectedItems.Clear();
                }

                int firstIndex = Math.Min(anchorIndex, clickedIndex);
                int lastIndex = Math.Max(anchorIndex, clickedIndex);
                for (int index = firstIndex; index <= lastIndex; index++)
                {
                    GameEntry rangeGame = Games[index];
                    if (!GameList.SelectedItems.Contains(rangeGame))
                    {
                        GameList.SelectedItems.Add(rangeGame);
                    }
                }

                _selectionAnchor = anchor;
            }
            else
            {
                SelectSingleGame(game);
            }
        }
        else if (controlPressed)
        {
            if (GameList.SelectedItems.Contains(game))
            {
                GameList.SelectedItems.Remove(game);
            }
            else
            {
                GameList.SelectedItems.Add(game);
            }

            _selectionAnchor = game;
        }
        else
        {
            SelectSingleGame(game);
        }

        if (_isGridView || _isCarouselView)
        {
            GameGridScroll.Focus();
        }

        e.Handled = true;
    }

    private void SelectSingleGame(GameEntry game)
    {
        GameList.SelectedItems?.Clear();
        GameList.SelectedItem = game;
        _selectionAnchor = game;
    }

    private async void OnGridGameDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Border { Tag: GameEntry game })
        {
            GameList.SelectedItems?.Clear();
            GameList.SelectedItem = game;
            await LaunchSelectedGameAsync();
        }
    }

    private async void OnGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            int horizontal = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0;
            int vertical = e.Key == Key.Up ? -1 : e.Key == Key.Down ? 1 : 0;
            e.Handled = MoveSelectionByDirection(horizontal, vertical);
        }
        else if (e.Key == Key.Enter)
        {
            await LaunchSelectedGameAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.X)
        {
            OpenCurrentGameSettings();
            e.Handled = true;
        }
    }

    private async Task InitializeAsync()
    {
        try
        {
            Directory.CreateDirectory(XemuAppDataPaths.RootDirectory);
            await _displaySettings.LoadAsync();
            try
            {
                await LoadLibraryStateAsync();
                if (_isBigScreen && _isGridView)
                {
                    _isCarouselView = false;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                Logger.Error<XemuLibraryView>("Could not load saved Xemu library state.");
                Logger.LogExceptionDetails<XemuLibraryView>(ex);
                _libraryStateLoadWarning = "Saved library state could not be loaded; excluded games may reappear.";
                _excludedGamePaths.Clear();
            }

            UpdateViewMode();
            if (!_displaySettings.HasSavedZoom
                && _libraryStateZoom is double legacyZoom
                && double.IsFinite(legacyZoom))
            {
                _displaySettings.SetZoomLevel(Math.Clamp(
                    legacyZoom,
                    XemuLibraryDisplaySettings.MinimumZoom,
                    XemuLibraryDisplaySettings.MaximumZoom));
            }

            ZoomSlider.Value = _displaySettings.ZoomLevel;
            ApplyGridZoom();
            _loadingLibraryState = false;

            string foldersFile = Path.Combine(XemuAppDataPaths.RootDirectory, "library-folders.json");
            if (File.Exists(foldersFile))
            {
                List<string>? savedFolders = JsonSerializer.Deserialize<List<string>>(
                    await File.ReadAllTextAsync(foldersFile));
                if (savedFolders != null)
                {
                    _folders.AddRange(savedFolders.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase));
                }
            }

            UpdateFoldersText();
            bool installed = await _backend.IsInstalledAsync();
            InstallMenuItem.IsVisible = !installed;
            await ScanLibraryAsync();
        }
        catch (Exception ex)
        {
            ShowError("Could not initialize the Xemu library.", ex);
        }
    }

    private async void OnAddFolderClick(object? sender, RoutedEventArgs e)
    {
        TopLevel? topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null)
        {
            StatusText.Text = "The folder picker is unavailable.";
            return;
        }

        try
        {
            IReadOnlyList<IStorageFolder> selected = await topLevel.StorageProvider.OpenFolderPickerAsync(
                new FolderPickerOpenOptions
                {
                    Title = "Select Xemu Game Folder",
                    AllowMultiple = false
                });
            if (selected.Count == 0)
            {
                return;
            }

            string path = selected[0].Path.LocalPath;
            if (!_folders.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                _folders.Add(path);
                try
                {
                    await SaveFoldersAsync();
                }
                catch
                {
                    _folders.Remove(path);
                    throw;
                }

                UpdateFoldersText();
                await ScanLibraryAsync();
            }
        }
        catch (Exception ex)
        {
            ShowError("Could not add the Xemu game folder.", ex);
        }
    }

    private async void OnScanClick(object? sender, RoutedEventArgs e) => await ScanLibraryAsync();

    private async void OnAddFileClick(object? sender, RoutedEventArgs e)
    {
        TopLevel? topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null)
        {
            StatusText.Text = "The file picker is unavailable.";
            return;
        }

        try
        {
            IReadOnlyList<IStorageFile> selected = await topLevel.StorageProvider.OpenFilePickerAsync(
                new FilePickerOpenOptions
                {
                    Title = "Select Xemu Game File",
                    AllowMultiple = false,
                    FileTypeFilter = new[]
                    {
                        new FilePickerFileType("Xbox Game Images")
                        {
                            Patterns = new[]
                            {
                                "*.iso", "*.xiso"
                            }
                        }
                    }
                });
            if (selected.Count == 0)
            {
                return;
            }

            await AddGameFilesAsync(new[]
            {
                selected[0].Path.LocalPath
            });
        }
        catch (Exception ex)
        {
            ShowError("Could not add the Xemu game file.", ex);
        }
    }

    private async Task AddGameFilesAsync(IEnumerable<string> paths)
    {
        List<string> addedFolders = new List<string>();
        List<string> removedExclusions = new List<string>();
        int validGameFiles = 0;

        foreach (string path in paths)
        {
            if (!XemuLibraryState.IsSupportedGameImage(path) || !File.Exists(path))
            {
                continue;
            }

            validGameFiles++;
            string normalizedPath = XemuLibraryState.NormalizeGamePath(path);
            string? folder = Path.GetDirectoryName(normalizedPath);
            if (folder != null && !_folders.Contains(folder, StringComparer.OrdinalIgnoreCase))
            {
                _folders.Add(folder);
                addedFolders.Add(folder);
            }

            if (_excludedGamePaths.Remove(normalizedPath))
            {
                removedExclusions.Add(normalizedPath);
            }
        }

        if (validGameFiles == 0)
        {
            StatusText.Text = "Select existing .iso or .xiso game files.";
            return;
        }

        try
        {
            if (addedFolders.Count > 0)
            {
                await SaveFoldersAsync();
            }

            if (removedExclusions.Count > 0)
            {
                await SaveLibraryStateAsync();
            }
        }
        catch (Exception persistenceException)
        {
            foreach (string folder in addedFolders)
            {
                _folders.Remove(folder);
            }

            foreach (string path in removedExclusions)
            {
                _excludedGamePaths.Add(path);
            }

            try
            {
                if (addedFolders.Count > 0)
                {
                    await SaveFoldersAsync();
                }

                if (removedExclusions.Count > 0)
                {
                    await SaveLibraryStateAsync();
                }
            }
            catch (Exception rollbackException)
            {
                Logger.Error<XemuLibraryView>("Could not restore saved library state after adding game files failed.");
                Logger.LogExceptionDetails<XemuLibraryView>(rollbackException);
            }

            throw new IOException("The Xemu library change could not be saved.", persistenceException);
        }

        UpdateFoldersText();
        await ScanLibraryAsync();
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.Contains(DataFormat.File))
        {
            e.DragEffects = DragDropEffects.Copy;
            DragOverlay.IsVisible = true;
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => DragOverlay.IsVisible = false;

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        DragOverlay.IsVisible = false;
        if (e.DataTransfer.TryGetFiles() is not { } files)
        {
            return;
        }

        try
        {
            await AddGameFilesAsync(files.Select(file => file.Path.LocalPath));
        }
        catch (Exception ex)
        {
            ShowError("Could not add dropped Xemu game files.", ex);
        }
    }

    private async void OnRemoveFolderClick(object? sender, RoutedEventArgs e)
    {
        if (FolderCombo.SelectedItem is not string folder)
        {
            StatusText.Text = "Select a folder to remove.";
            return;
        }

        try
        {
            _folders.Remove(folder);
            await SaveFoldersAsync();
            UpdateFoldersText();
            await ScanLibraryAsync();
        }
        catch (Exception ex)
        {
            if (!_folders.Contains(folder, StringComparer.OrdinalIgnoreCase))
            {
                _folders.Add(folder);
                UpdateFoldersText();
            }

            ShowError("Could not remove the Xemu game folder.", ex);
        }
    }

    private async void OnInstallClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            StatusText.Text = "Installing Xemu...";
            await _backend.InstallAsync();
            InstallMenuItem.IsVisible = false;
            StatusText.Text = $"Xemu {_backend.GetInstalledVersion()} installed.";
        }
        catch (Exception ex)
        {
            ShowError("Xemu installation failed.", ex);
        }
    }

    private async void OnUpdateClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            StatusText.Text = "Checking for Xemu updates...";
            if (await _backend.IsUpdateAvailableAsync())
            {
                await _backend.UpdateAsync();
                StatusText.Text = $"Xemu updated to {_backend.GetInstalledVersion()}.";
            }
            else
            {
                StatusText.Text = $"Xemu is up to date ({_backend.GetInstalledVersion()}).";
            }
        }
        catch (Exception ex)
        {
            ShowError("Could not check for or install Xemu updates.", ex);
        }
    }

    private async Task ScanLibraryAsync()
    {
        try
        {
            StatusText.Text = "Scanning game folders...";
            _gameInfoLoadWarning = null;
            try
            {
                _savedGameInfo = XemuLibraryPageViewModel.LoadSavedGameInfo();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                Logger.Error<XemuLibraryView>("Could not load saved Xemu game metadata.");
                Logger.LogExceptionDetails<XemuLibraryView>(ex);
                _savedGameInfo = new Dictionary<string, XemuLibraryPageViewModel.SavedGameInfo>(
                    StringComparer.OrdinalIgnoreCase);
                _gameInfoLoadWarning = "Saved game details could not be loaded.";
            }

            _allGames.Clear();
            foreach (string folder in _folders)
            {
                if (Directory.Exists(folder))
                {
                    _allGames.AddRange(await _backend.ScanLibraryAsync(folder));
                }
            }

            List<GameEntry> uniqueGames = _allGames
                .GroupBy(game => Path.GetFullPath(game.FilePath), StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .Where(game => !_excludedGamePaths.Contains(XemuLibraryState.NormalizeGamePath(game.FilePath)))
                .ToList();
            await _backend.AttachPlaytimeAsync(uniqueGames);

            foreach (GameEntry game in uniqueGames)
            {
                game.Metadata = _metadata;
            }

            _allGames.Clear();
            _allGames.AddRange(uniqueGames);
            UpdateFooterSummary();
            ApplySearch();
            if (_isBigScreen)
            {
                Dispatcher.UIThread.Post(FocusGameSelection, DispatcherPriority.Loaded);
            }

            List<string> warnings = new[]
                {
                    _displaySettings.LoadWarning, _libraryStateLoadWarning, _gameInfoLoadWarning
                }
                .OfType<string>()
                .Where(warning => !string.IsNullOrWhiteSpace(warning))
                .ToList();
            StatusText.Text = warnings.Count == 0
                ? $"{uniqueGames.Count} game(s) found."
                : $"{uniqueGames.Count} game(s) found. {string.Join(" ", warnings)}";
            _ = LoadMetadataAsync(uniqueGames);
        }
        catch (Exception ex)
        {
            ShowError("Could not scan the Xemu game library.", ex);
        }
    }

    private async Task SaveFoldersAsync()
    {
        string file = Path.Combine(XemuAppDataPaths.RootDirectory, "library-folders.json");
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(_folders, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
    }

    private async Task LoadLibraryStateAsync()
    {
        string path = GetLibraryStatePath();
        if (!File.Exists(path))
        {
            return;
        }

        using JsonDocument state = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        JsonElement root = state.RootElement;
        _excludedGamePaths.UnionWith(XemuLibraryState.ReadExcludedGamePaths(root));
        if (root.TryGetProperty("IsGridView", out JsonElement gridView)
            && gridView.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            _isGridView = gridView.GetBoolean();
        }

        if (root.TryGetProperty("IsCarouselView", out JsonElement carouselView)
            && carouselView.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            _isCarouselView = carouselView.GetBoolean();
        }

        if (_isGridView)
        {
            _isCarouselView = false;
        }

        if (root.TryGetProperty("Zoom", out JsonElement zoom) && zoom.ValueKind == JsonValueKind.Number)
        {
            double savedZoom = zoom.GetDouble();
            if (double.IsFinite(savedZoom))
            {
                _libraryStateZoom = savedZoom;
            }
        }

        if (root.TryGetProperty("SortTag", out JsonElement sortTag)
            && sortTag.ValueKind == JsonValueKind.String)
        {
            string? savedSortTag = sortTag.GetString();
            ComboBoxItem? savedSort = SortCombo.Items
                .OfType<ComboBoxItem>()
                .FirstOrDefault(item => item.Tag?.ToString() == savedSortTag);
            if (savedSort != null)
            {
                SortCombo.SelectedItem = savedSort;
            }
        }
    }

    private async Task SaveLibraryStateAsync()
    {
        await _libraryStateSaveLock.WaitAsync();
        try
        {
            string? sortTag = (SortCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            string serialized = JsonSerializer.Serialize(new
            {
                ExcludedGamePaths = _excludedGamePaths.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray(),
                IsGridView = _isGridView,
                IsCarouselView = _isCarouselView,
                SortTag = sortTag
            }, new JsonSerializerOptions
            {
                WriteIndented = true
            });
            await File.WriteAllTextAsync(GetLibraryStatePath(), serialized);
        }
        finally
        {
            _libraryStateSaveLock.Release();
        }
    }

    private static string GetLibraryStatePath()
        => Path.Combine(XemuAppDataPaths.RootDirectory, "library-state.json");

    private void ApplySearch()
    {
        string? selectedPath = (GameList.SelectedItem as GameEntry)?.FilePath;
        string query = SearchBox.Text?.Trim() ?? string.Empty;
        IEnumerable<GameEntry> visibleGames = _allGames
            .Where(game => game.Name.Contains(query, StringComparison.OrdinalIgnoreCase));

        if (SortCombo.SelectedItem is ComboBoxItem { Tag: string sortTag })
        {
            string[] sortParts = sortTag.Split('_');
            bool ascending = sortParts.Length > 1 && sortParts[1] == "asc";
            visibleGames = sortParts[0] switch
            {
                "compat" => ascending
                    ? visibleGames.OrderBy(game => GetCompatibilityRank(game.CompatibilityStatus))
                        .ThenBy(game => game.Name, StringComparer.OrdinalIgnoreCase)
                    : visibleGames.OrderByDescending(game => GetCompatibilityRank(game.CompatibilityStatus))
                        .ThenBy(game => game.Name, StringComparer.OrdinalIgnoreCase),
                "titleId" => ascending
                    ? visibleGames.OrderBy(game => game.TitleId ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                    : visibleGames.OrderByDescending(game => game.TitleId ?? string.Empty, StringComparer.OrdinalIgnoreCase),
                "lastPlayed" => ascending
                    ? visibleGames.OrderBy(game => game.LastPlayed ?? DateTime.MinValue)
                    : visibleGames.OrderByDescending(game => game.LastPlayed ?? DateTime.MinValue),
                "timePlayed" => ascending
                    ? visibleGames.OrderBy(game => game.TimePlayed)
                    : visibleGames.OrderByDescending(game => game.TimePlayed),
                _ => ascending
                    ? visibleGames.OrderBy(game => game.Name, StringComparer.OrdinalIgnoreCase)
                    : visibleGames.OrderByDescending(game => game.Name, StringComparer.OrdinalIgnoreCase)
            };
        }

        Games.Clear();
        foreach (GameEntry game in visibleGames)
        {
            Games.Add(game);
        }

        ScheduleGridZoom();
        BigScreenEmptyState.IsVisible = _isBigScreen && Games.Count == 0;
        BigScreenEmptyMessage.Text = _allGames.Count == 0
            ? "No games are available in your Xemu library."
            : "No games match your search.";

        if (selectedPath != null)
        {
            GameEntry? selectedGame = Games.FirstOrDefault(game => string.Equals(game.FilePath, selectedPath, StringComparison.OrdinalIgnoreCase));
            if (selectedGame != null)
            {
                GameList.SelectedItem = selectedGame;
                return;
            }
        }

        if (_isBigScreen)
        {
            GameList.SelectedItem = Games.FirstOrDefault();
        }
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e) => ApplySearch();

    private async void OnSortChanged(object? sender, SelectionChangedEventArgs e)
    {
        ApplySearch();
        if (!_loadingLibraryState)
        {
            await SaveLibraryStateWithErrorHandlingAsync();
        }
    }

    private static int GetCompatibilityRank(string? status)
        => status?.ToLowerInvariant() switch
        {
            "perfect" => 5,
            "playable" or "ingame" or "great" => 4,
            "starts" or "menu" => 3,
            "intro" or "boot" => 2,
            "broken" or "no boot" or "crash" => 1,
            _ => 0
        };

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        HashSet<GameEntry> selectedGames = GameList.SelectedItems?.OfType<GameEntry>().ToHashSet() ?? new HashSet<GameEntry>();
        if (GameList.SelectedItem is GameEntry selectedGame)
        {
            selectedGames.Add(selectedGame);
            _selectionAnchor = selectedGame;
        }
        else if (selectedGames.Count == 0)
        {
            _selectionAnchor = null;
        }

        foreach (GameEntry entry in _allGames)
        {
            entry.IsSelected = selectedGames.Contains(entry);
        }

        int selectedCount = selectedGames.Count;
        SelectedGamesCountText.Text = selectedCount == 1
            ? selectedGames.First().Name
            : $"{selectedCount} games selected";
        FooterSelectionActions.IsVisible = selectedCount > 0;
        FooterSettingsButton.IsVisible = selectedCount == 1;
        FooterGameInfoButton.IsVisible = selectedCount == 1;
        SelectionDivider.IsVisible = selectedCount > 0;
        _ = SetSelectedGameArtworkAsync(GameList.SelectedItem as GameEntry);
    }

    private void UpdateFooterSummary()
    {
        if (_allGames.Count == 0)
        {
            SetFooterCompatibilitySummaries(new Dictionary<string, int>());
            FooterSummaryText.Text = "0 Xbox Games";
            BigScreenCompatibilitySummaryText.Text = FooterSummaryText.Text;
            return;
        }

        Dictionary<string, int> counts = _allGames
            .GroupBy(game => GetCompatibilityCategory(game.CompatibilityStatus))
            .ToDictionary(group => group.Key, group => group.Count());
        SetFooterCompatibilitySummaries(counts);
        FooterSummaryText.Text = $"{_allGames.Count} Xbox Games";
        BigScreenCompatibilitySummaryText.Text = BuildBigScreenCompatibilitySummary(counts);
    }

    private void SetFooterCompatibilitySummaries(IReadOnlyDictionary<string, int> counts)
    {
        SetFooterCompatibilitySummary("Broken", counts, FooterBrokenSummary, FooterBrokenCount);
        SetFooterCompatibilitySummary("Intro", counts, FooterIntroSummary, FooterIntroCount);
        SetFooterCompatibilitySummary("Starts", counts, FooterStartsSummary, FooterStartsCount);
        SetFooterCompatibilitySummary("Playable", counts, FooterPlayableSummary, FooterPlayableCount);
        SetFooterCompatibilitySummary("Perfect", counts, FooterPerfectSummary, FooterPerfectCount);
        SetFooterCompatibilitySummary("Unknown", counts, FooterUnknownSummary, FooterUnknownCount);
        FooterSummaryDivider.IsVisible = counts.Count > 0;
    }

    private static void SetFooterCompatibilitySummary(
        string category,
        IReadOnlyDictionary<string, int> counts,
        StackPanel summary,
        TextBlock countText)
    {
        bool hasCount = counts.TryGetValue(category, out int count);
        summary.IsVisible = hasCount;
        countText.Text = hasCount ? count.ToString() : string.Empty;
    }

    private string BuildBigScreenCompatibilitySummary(IReadOnlyDictionary<string, int> counts)
    {
        List<string> parts = new List<string>();
        AddCompatibilityCount(parts, "🔴", "Broken", counts);
        AddCompatibilityCount(parts, "🟠", "Intro", counts);
        AddCompatibilityCount(parts, "🟡", "Starts", counts);
        AddCompatibilityCount(parts, "🟢", "Playable", counts);
        AddCompatibilityCount(parts, "🔵", "Perfect", counts);
        AddCompatibilityCount(parts, "⚪", "Unknown", counts);
        return parts.Count > 0
            ? $"{string.Join("  ", parts)}  |  {_allGames.Count} Xbox Games"
            : $"{_allGames.Count} Xbox Games";
    }

    private static void AddCompatibilityCount(
        ICollection<string> parts,
        string marker,
        string category,
        IReadOnlyDictionary<string, int> counts)
    {
        if (counts.TryGetValue(category, out int count))
        {
            parts.Add($"{marker} {count}");
        }
    }

    private async Task SetSelectedGameArtworkAsync(GameEntry? game)
    {
        int requestVersion = Interlocked.Increment(ref _backCoverRequestVersion);
        string? path = game == null
            ? null
            : await XemuArtworkService.GetBackCoverPathAsync(game, XemuAppDataPaths.CoversDirectory);
        if (game != null && !_isBigScreen)
        {
            game.BackCoverPath = path;
        }

        if (!_isBigScreen)
        {
            return;
        }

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
                Logger.Warning<XemuLibraryView>($"Could not display back-cover artwork for '{game?.Name}'.");
                Logger.LogExceptionDetails<XemuLibraryView>(ex);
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
        LibraryBackCoverBackground.Source = bitmap;
    }

    private static string GetCompatibilityCategory(string? status)
        => status?.Trim().ToLowerInvariant() switch
        {
            "perfect" => "Perfect",
            "playable" or "ingame" or "great" => "Playable",
            "starts" or "menu" => "Starts",
            "intro" or "boot" => "Intro",
            "broken" or "no boot" or "crash" => "Broken",
            _ => "Unknown"
        };

    private async Task LoadMetadataAsync(IReadOnlyList<GameEntry> games)
    {
        try
        {
            await _metadata.LoadAsync();
            foreach (GameEntry game in games)
            {
                (string? rating, string? titleId) = _metadata.GetCompatibility(game.Name);
                game.CompatibilityStatus = rating;
                game.TitleId = titleId;
                game.Tag = titleId == null ? null : _metadata.GetTagFromTitleId(titleId);
                if (_savedGameInfo.TryGetValue(Path.GetFullPath(game.FilePath), out XemuLibraryPageViewModel.SavedGameInfo? savedInfo))
                {
                    game.TitleId = savedInfo.TitleId ?? game.TitleId;
                    game.Tag = savedInfo.Tag ?? game.Tag;
                    game.CompatibilityStatus = savedInfo.CompatibilityStatus ?? game.CompatibilityStatus;
                }

                game.BoxArtPath = _metadata.GetBoxArtPath(game.TitleId ?? game.Tag ?? game.Name)
                                  ?? _metadata.GetBoxArtPath(game.Name);
            }

            string? selectedPath = (GameList.SelectedItem as GameEntry)?.FilePath;
            ApplySearch();
            UpdateFooterSummary();
            if (selectedPath != null)
            {
                GameEntry? selectedGame = Games.FirstOrDefault(game => string.Equals(game.FilePath, selectedPath, StringComparison.OrdinalIgnoreCase));
                if (selectedGame != null)
                {
                    GameList.SelectedItem = selectedGame;
                }
            }
        }
        catch (Exception ex)
        {
            ShowError("Could not load Xemu game metadata.", ex);
        }
    }

    private async Task DownloadGameArtworkAsync(GameEntry game)
    {
        try
        {
            string lookupKey = game.TitleId ?? game.Tag ?? game.Name;
            await _metadata.DownloadBoxArtAsync(lookupKey);
            game.BoxArtPath = _metadata.GetBoxArtPath(lookupKey) ?? _metadata.GetBoxArtPath(game.Name);
        }
        catch (Exception ex)
        {
            Logger.Warning<XemuLibraryView>($"Could not download artwork for '{game.Name}'.");
            Logger.LogExceptionDetails<XemuLibraryView>(ex);
        }
    }

    private async Task DownloadMissingGridArtworkAsync()
    {
        foreach (GameEntry game in Games)
        {
            if (!string.IsNullOrWhiteSpace(game.BoxArtPath) || !_artworkAttempts.Add(game.FilePath))
            {
                continue;
            }

            await DownloadGameArtworkAsync(game);
        }
    }

    private async void OnGameListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down
            && (_isBigScreen || e.KeyModifiers == KeyModifiers.None))
        {
            int horizontal = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0;
            int vertical = e.Key == Key.Up ? -1 : e.Key == Key.Down ? 1 : 0;
            MoveSelectionByDirection(horizontal, vertical);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            await LaunchSelectedGameAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.X)
        {
            OpenCurrentGameSettings();
            e.Handled = true;
        }
    }

    private async void OnGameDoubleTapped(object? sender, TappedEventArgs e) => await LaunchSelectedGameAsync();

    public void MoveSelection(int offset)
    {
        if (Games.Count == 0)
        {
            return;
        }

        int currentIndex = GameList.SelectedIndex;
        int nextIndex = currentIndex < 0 ? 0 : WrapIndex(currentIndex, offset, Games.Count);
        GameList.SelectedIndex = nextIndex;
        if (_isCarouselView)
        {
            GameGridScroll.Focus();
            double itemWidth = 190 * ZoomSlider.Value;
            double horizontalOffset = GetScrollOffsetForItem(
                GameGridScroll.Offset.X,
                GameGridScroll.Viewport.Width,
                nextIndex * (itemWidth + 12),
                itemWidth,
                GameGridScroll.Extent.Width);
            GameGridScroll.Offset = new Point(
                horizontalOffset,
                GameGridScroll.Offset.Y);
        }
        else if (_isGridView)
        {
            GameGridScroll.Focus();
            double itemWidth = 190 * ZoomSlider.Value;
            double itemHeight = 285 * ZoomSlider.Value;
            int columns = Math.Max(1, (int)(GameGridScroll.Viewport.Width / itemWidth));
            int row = nextIndex / columns;
            double verticalOffset = GetScrollOffsetForItem(
                GameGridScroll.Offset.Y,
                GameGridScroll.Viewport.Height,
                row * itemHeight,
                itemHeight,
                GameGridScroll.Extent.Height);
            GameGridScroll.Offset = new Point(
                GameGridScroll.Offset.X,
                verticalOffset);
        }
        else
        {
            GameList.Focus();
        }
    }

    public bool IsGameSelectionFocused
    {
        get
        {
            return _isGridView || _isCarouselView
                ? IsControlOrDescendantFocused(GameGridScroll)
                : IsControlOrDescendantFocused(GameList);
        }
    }

    private static bool IsControlOrDescendantFocused(Control control)
        => control.IsFocused || control.GetVisualDescendants()
            .OfType<Control>()
            .Any(descendant => descendant.IsFocused);

    public void FocusGameSelection()
    {
        if (GameList.SelectedIndex < 0 && Games.Count > 0)
        {
            GameList.SelectedIndex = 0;
        }

        if (_isGridView || _isCarouselView)
        {
            GameGridScroll.Focus();
        }
        else
        {
            GameList.Focus();
        }
    }

    public bool MoveSelectionByDirection(int horizontal, int vertical)
    {
        if (Games.Count == 0)
        {
            return false;
        }

        int currentIndex = GameList.SelectedIndex;
        if (currentIndex < 0)
        {
            MoveSelection(0);
            return true;
        }

        if (_isCarouselView && vertical != 0)
        {
            return false;
        }

        if (_isGridView && vertical != 0)
        {
            int columns = Math.Max(1, (int)(GameGridScroll.Viewport.Width / (190 * ZoomSlider.Value)));
            int gridOffset = vertical * columns + horizontal;
            if (gridOffset == 0)
            {
                return false;
            }

            MoveSelection(gridOffset);
            return true;
        }

        int offset = horizontal != 0 ? horizontal : vertical;
        if (offset == 0)
        {
            return false;
        }

        MoveSelection(offset);
        return true;
    }

    internal static int WrapIndex(int currentIndex, int offset, int itemCount)
    {
        if (itemCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(itemCount), "At least one item is required.");
        }

        if (currentIndex < 0)
        {
            return 0;
        }

        long wrappedIndex = ((long)currentIndex + offset) % itemCount;
        return (int)((wrappedIndex + itemCount) % itemCount);
    }

    internal static double GetScrollOffsetForItem(
        double currentOffset,
        double viewportSize,
        double itemStart,
        double itemSize,
        double extentSize)
    {
        double maxOffset = Math.Max(0, extentSize - viewportSize);
        if (itemStart < currentOffset)
        {
            currentOffset = itemStart;
        }
        else if (itemStart + itemSize > currentOffset + viewportSize)
        {
            currentOffset = itemStart + itemSize - viewportSize;
        }

        return Math.Clamp(currentOffset, 0, maxOffset);
    }

    public Task LaunchCurrentGameAsync() => LaunchSelectedGameAsync();

    public void OpenCurrentGameSettings()
    {
        if (GameList.SelectedItem is GameEntry game)
        {
            App.Services.GetRequiredService<NavigationService>().NavigateToPerGameSettings(game);
        }
    }

    public void OpenCurrentGameInfo(bool focusRename = false)
    {
        if (GameList.SelectedItem is GameEntry game)
        {
            App.Services.GetRequiredService<NavigationService>().NavigateToGameInfo(game, focusRename);
        }
    }

    private async void OnLaunchClick(object? sender, RoutedEventArgs e) => await LaunchSelectedGameAsync();

    private async Task LaunchSelectedGameAsync()
    {
        if (GameList.SelectedItem is not GameEntry game)
        {
            StatusText.Text = "Select a game to launch.";
            return;
        }

        try
        {
            if (!await _backend.IsInstalledAsync())
            {
                StatusText.Text = "Install Xemu before launching a game.";
                return;
            }

            StatusText.Text = $"Launching {game.Name}...";
            await _backend.LaunchGameAsync(game);
            StatusText.Text = $"Xemu launched for {game.Name}.";
        }
        catch (Exception ex)
        {
            ShowError($"Could not launch {game.Name}.", ex);
        }
    }

    private void OnPerGameSettingsClick(object? sender, RoutedEventArgs e)
    {
        if (GameList.SelectedItem is GameEntry game)
        {
            App.Services.GetRequiredService<NavigationService>().NavigateToPerGameSettings(game);
        }
    }

    private GameEntry? SelectContextGame(object? sender)
    {
        if (sender is not MenuItem { Tag: GameEntry game })
        {
            return null;
        }

        GameList.SelectedItems?.Clear();
        GameList.SelectedItem = game;
        return game;
    }

    private async void OnContextLaunchClick(object? sender, RoutedEventArgs e)
    {
        if (SelectContextGame(sender) != null)
        {
            await LaunchSelectedGameAsync();
        }
    }

    private void OnContextGameInfoClick(object? sender, RoutedEventArgs e)
    {
        if (SelectContextGame(sender) is GameEntry game)
        {
            App.Services.GetRequiredService<NavigationService>().NavigateToGameInfo(game);
        }
    }

    private void OnContextSettingsClick(object? sender, RoutedEventArgs e)
    {
        if (SelectContextGame(sender) != null)
        {
            OnPerGameSettingsClick(sender, e);
        }
    }

    private void OnContextRenameClick(object? sender, RoutedEventArgs e)
    {
        if (SelectContextGame(sender) is not GameEntry game)
        {
            return;
        }

        App.Services.GetRequiredService<NavigationService>().NavigateToGameInfo(game, true);
    }

    private void OnContextOpenFolderClick(object? sender, RoutedEventArgs e)
    {
        if (SelectContextGame(sender) != null)
        {
            OnOpenGameFolderClick(sender, e);
        }
    }

    private void OnContextRemoveClick(object? sender, RoutedEventArgs e)
    {
        if (SelectContextGame(sender) != null)
        {
            OnRemoveGameClick(sender, e);
        }
    }

    private void OnFooterGameInfoClick(object? sender, RoutedEventArgs e)
    {
        if (GameList.SelectedItem is GameEntry game)
        {
            App.Services.GetRequiredService<NavigationService>().NavigateToGameInfo(game);
        }
    }

    private void OnClearSelectionClick(object? sender, RoutedEventArgs e)
    {
        GameList.SelectedItems?.Clear();
        GameList.SelectedItem = null;
    }

    private void OnOpenGameFolderClick(object? sender, RoutedEventArgs e)
    {
        if (GameList.SelectedItem is not GameEntry game)
        {
            StatusText.Text = "Select a game to open its folder.";
            return;
        }

        string? folder = Path.GetDirectoryName(game.FilePath);
        if (folder == null || !Directory.Exists(folder))
        {
            StatusText.Text = "The game folder could not be found.";
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowError("Could not open the game folder.", ex);
        }
    }

    public async Task<bool> RenameGameAsync(GameEntry game, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName))
        {
            StatusText.Text = "Enter a new game title.";
            return false;
        }

        string previousPath = game.FilePath;
        string previousId = game.Id;
        string previousName = game.Name;
        try
        {
            XemuGameRenameService.Rename(game, newName, game.CompatibilityStatus, game.TitleId, _metadata);
            await _backend.MigrateGameIdentityAsync(previousPath, previousId, previousName, game);
            _excludedGamePaths.Remove(XemuLibraryState.NormalizeGamePath(previousPath));
            await SaveLibraryStateAsync();
            ApplySearch();
            GameList.SelectedItem = game;
            StatusText.Text = $"Renamed game to {game.Name}.";
            return true;
        }
        catch (Exception ex)
        {
            ShowError($"Could not rename {previousName}.", ex);
            return false;
        }
    }

    private async void OnRemoveGameClick(object? sender, RoutedEventArgs e)
    {
        List<GameEntry> selectedGames = GameList.SelectedItems?.OfType<GameEntry>().ToList() ?? new List<GameEntry>();
        if (selectedGames.Count == 0 && GameList.SelectedItem is GameEntry selectedGame)
        {
            selectedGames.Add(selectedGame);
        }

        if (selectedGames.Count == 0)
        {
            StatusText.Text = "Select a game to remove from the library.";
            return;
        }

        List<string> newlyExcludedPaths = new List<string>();
        try
        {
            newlyExcludedPaths = selectedGames
                .Select(game => XemuLibraryState.NormalizeGamePath(game.FilePath))
                .Where(_excludedGamePaths.Add)
                .ToList();
            await SaveLibraryStateAsync();
        }
        catch (Exception ex)
        {
            foreach (string path in newlyExcludedPaths)
            {
                _excludedGamePaths.Remove(path);
            }

            ShowError("Could not remove the selected games from the library.", ex);
            return;
        }

        foreach (GameEntry game in selectedGames)
        {
            _allGames.Remove(game);
        }

        UpdateFooterSummary();
        ApplySearch();
        StatusText.Text = $"Removed {selectedGames.Count} game(s) from the library. Game files were not deleted.";
    }

    private async void OnDeleteGameFileClick(object? sender, RoutedEventArgs e)
    {
        GameEntry? game = sender is MenuItem { Tag: GameEntry contextGame }
            ? contextGame
            : GameList.SelectedItem as GameEntry;
        if (game == null)
        {
            StatusText.Text = "Select a game file to delete.";
            return;
        }

        string fullPath = XemuLibraryState.NormalizeGamePath(game.FilePath);
        if (!XemuLibraryState.IsSupportedGameImage(fullPath))
        {
            StatusText.Text = "Only .iso and .xiso game files can be deleted here.";
            return;
        }

        if (!File.Exists(fullPath))
        {
            StatusText.Text = "The selected game file no longer exists.";
            return;
        }

        if (TopLevel.GetTopLevel(this) is not Window owner)
        {
            StatusText.Text = "The delete confirmation dialog is unavailable.";
            return;
        }

        ConfirmDeleteGameDialog dialog = new ConfirmDeleteGameDialog
        {
            GamePath = fullPath
        };
        ActiveGamepadDialog = dialog;
        bool confirmed;
        try
        {
            confirmed = await dialog.ShowDialog<bool>(owner);
        }
        finally
        {
            ActiveGamepadDialog = null;
        }

        if (!confirmed)
        {
            return;
        }

        try
        {
            File.Delete(fullPath);
        }
        catch (Exception ex)
        {
            ShowError($"Could not delete {game.Name}.", ex);
            return;
        }

        if (ReferenceEquals(GameList.SelectedItem, game))
        {
            GameList.SelectedItem = null;
        }

        _allGames.Remove(game);
        bool removedExclusion = _excludedGamePaths.Remove(fullPath);
        UpdateFooterSummary();
        ApplySearch();
        if (!removedExclusion)
        {
            StatusText.Text = $"Deleted {game.Name} from disk.";
            return;
        }

        try
        {
            await SaveLibraryStateAsync();
            StatusText.Text = $"Deleted {game.Name} from disk.";
        }
        catch (Exception ex)
        {
            Logger.Error<XemuLibraryView>("The game file was deleted, but the updated library state could not be saved.");
            Logger.LogExceptionDetails<XemuLibraryView>(ex);
            StatusText.Text = $"Deleted {game.Name}, but could not save the updated library state: {ex.Message}";
        }
    }

    private void UpdateFoldersText()
    {
        FolderCombo.ItemsSource = null;
        FolderCombo.ItemsSource = _folders.ToArray();
        if (_folders.Count > 0 && FolderCombo.SelectedIndex < 0)
        {
            FolderCombo.SelectedIndex = 0;
        }
    }

    private void ShowError(string message, Exception ex)
    {
        Logger.Error<XemuLibraryView>(message);
        Logger.LogExceptionDetails<XemuLibraryView>(ex);
        StatusText.Text = $"{message} {ex.Message}";
    }
}