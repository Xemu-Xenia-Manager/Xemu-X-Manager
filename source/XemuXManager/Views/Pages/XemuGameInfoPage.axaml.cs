using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using XemuXManager.Database;
using XemuXManager.Database.Models.Xbox;
using XemuXManager.Logging;
using XemuXManager.Services;
using XemuXManager.Xemu;
using XemuXManager.ViewModels.Pages;
using XemuXManager.Views.Dialogs;

namespace XemuXManager.Views.Pages;

public partial class XemuGameInfoPage : UserControl
{
    private GameEntry _game = null!;
    private Action _goBack = null!;
    private Func<GameEntry, string, Task<bool>> _renameGame = null!;
    private Action? _openPerGameSettings;

    private XemuMetadata _metadata = new XemuMetadata();
    private Bitmap? _frontArtBitmap;
    private Bitmap? _backArtBitmap;
    private XboxGameCatalog? _catalog;
    private XboxGameCatalogEntry? _selectedCatalogEntry;
    private Task<XboxGameCatalog>? _catalogLoadTask;
    private string? _developmentCatalogPath;
    private string? _userCatalogPath;
    private string? _frontArtPath;
    private string? _backArtPath;
    private bool _isCatalogSearchInProgress;
    private bool _isCatalogSaveInProgress;
    private bool _backArtworkAttempted;
    private bool _focusRenameOnAttach;

    public IGamepadNavigableDialog? ActiveGamepadDialog { get; private set; }

    public XemuGameInfoPage()
    {
        InitializeComponent();
    }

    public XemuGameInfoPage(
        GameEntry game,
        Action goBack,
        Func<GameEntry, string, Task<bool>> renameGame,
        bool focusRename = false,
        Action? openPerGameSettings = null,
        bool showBackButton = true) : this()
    {
        _game = game;
        _goBack = goBack;
        _renameGame = renameGame;
        _openPerGameSettings = openPerGameSettings;
        _metadata = game.Metadata ?? new XemuMetadata();
        _metadata.Initialize(XemuAppDataPaths.CoversDirectory);
        _focusRenameOnAttach = focusRename;
        BackButton.IsVisible = showBackButton;

        _game.PropertyChanged += OnGamePropertyChanged;
        AttachedToVisualTree += (_, _) =>
        {
            if (_focusRenameOnAttach)
            {
                _focusRenameOnAttach = false;
                FocusRenameEditor();
            }
            else
            {
                GameInfoScrollViewer.Focus();
            }
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _game.PropertyChanged -= OnGamePropertyChanged;
            _frontArtBitmap?.Dispose();
            _backArtBitmap?.Dispose();
            _frontArtBitmap = null;
            _backArtBitmap = null;
        };
        UpdateGameDetails();
        _ = LoadLocalCatalogAsync();
        SetFrontArtwork(_game.BoxArtPath);
        _ = LoadBackArtworkAsync();
    }

    private void OnGamePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GameEntry.BoxArtPath))
        {
            SetFrontArtwork(_game.BoxArtPath, true);
        }
        else if (e.PropertyName == nameof(GameEntry.Name))
        {
            GameNameText.Text = _game.Name;
            RenameTextBox.Text = _game.Name;
            UpdateGameDetails();
        }
        else if (e.PropertyName is nameof(GameEntry.TitleId)
                 or nameof(GameEntry.Tag)
                 or nameof(GameEntry.CompatibilityStatus)
                 or nameof(GameEntry.PlaytimeDisplay)
                 or nameof(GameEntry.LastPlayed))
        {
            UpdateGameDetails();
            if (e.PropertyName == nameof(GameEntry.Tag))
            {
                _backArtworkAttempted = false;
                _ = LoadBackArtworkAsync();
            }
        }
    }

    private void OnBackClick(object? sender, RoutedEventArgs e) => _goBack();

    private async void OnGameIdLookupClick(object? sender, RoutedEventArgs e)
    {
        string input = GameIdTextBox.Text?.Trim() ?? string.Empty;
        if (input.Length == 0)
        {
            PageStatusText.Text = "Enter a Title ID, XDB tag, or game name.";
            return;
        }

        GameIdLookupButton.IsEnabled = false;
        try
        {
            PageStatusText.Text = "Looking up game information...";
            await _metadata.LoadAsync();
            (string? name, string? rating, string? titleId)? result = _metadata.Lookup(input);
            if (result == null)
            {
                PageStatusText.Text = "No match found. Try a Title ID, XDB tag, or game name.";
                return;
            }

            (string? name, string? rating, string? titleId) = result.Value;
            string? tag = titleId == null ? null : _metadata.GetTagFromTitleId(titleId);
            if (TopLevel.GetTopLevel(this) is not Window owner)
            {
                PageStatusText.Text = "The match confirmation dialog is unavailable.";
                return;
            }

            ConfirmGameInfoDialog dialog = new ConfirmGameInfoDialog(name, titleId, tag, rating);
            ActiveGamepadDialog = dialog;
            bool keepMatch;
            try
            {
                keepMatch = await dialog.ShowDialog<bool>(owner);
            }
            finally
            {
                ActiveGamepadDialog = null;
            }

            if (!keepMatch)
            {
                PageStatusText.Text = "Match not kept; game information was not changed.";
                return;
            }

            if (titleId != null)
            {
                _game.TitleId = titleId;
            }

            if (tag != null)
            {
                _game.Tag = tag;
            }

            if (rating != null)
            {
                _game.CompatibilityStatus = rating;
            }

            GameIdTextBox.Text = _game.Tag ?? _game.TitleId ?? input;
            UpdateGameDetails();

            bool saved = App.Services.GetRequiredService<XemuLibraryPageViewModel>().SaveGameInfo(_game);
            PageStatusText.Text = saved
                ? $"Kept {name ?? _game.Name} [{titleId ?? "no Game ID"}]."
                : "Match applied, but the game information could not be saved.";

            if (titleId != null)
            {
                await RefreshFrontArtworkAsync(titleId);
            }
        }
        catch (Exception ex)
        {
            Logger.Error<XemuGameInfoPage>($"Could not look up game information for '{input}'.");
            Logger.LogExceptionDetails<XemuGameInfoPage>(ex);
            PageStatusText.Text = $"Could not look up game information: {ex.Message}";
        }
        finally
        {
            GameIdLookupButton.IsEnabled = true;
        }
    }

    private async Task RefreshFrontArtworkAsync(string titleId)
    {
        try
        {
            await _metadata.DownloadBoxArtAsync(titleId, true);
            string? artworkPath = _metadata.GetBoxArtPath(titleId);
            if (artworkPath == null)
            {
                PageStatusText.Text = $"Saved the match, but no front cover was found for '{titleId}'.";
                return;
            }

            _game.BoxArtPath = artworkPath;
        }
        catch (Exception ex)
        {
            Logger.Error<XemuGameInfoPage>($"Could not refresh the front cover for '{_game.Name}'.");
            Logger.LogExceptionDetails<XemuGameInfoPage>(ex);
            PageStatusText.Text = $"Saved the match, but could not refresh the front cover: {ex.Message}";
        }
    }

    public void FocusRenameEditor()
    {
        RenameTextBox.Focus();
        RenameTextBox.SelectAll();
    }

    public bool PrepareGameInfoTextForKeyboard(TextBox textBox)
    {
        if (ReferenceEquals(textBox, RenameTextBox))
        {
            RenameTextBox.Text = _game.Name;
            RenameTextBox.SelectAll();
            return true;
        }

        if (ReferenceEquals(textBox, GameIdTextBox))
        {
            GameIdTextBox.SelectAll();
            return true;
        }

        if (ReferenceEquals(textBox, CatalogSearchTextBox))
        {
            CatalogSearchTextBox.SelectAll();
            return true;
        }

        return false;
    }

    public void FocusLaunchButton() => LaunchButton.Focus();

    private void OnScrollKeyDown(object? sender, KeyEventArgs e)
    {
        if (!ReferenceEquals(sender, GameInfoScrollViewer) || !GameInfoScrollViewer.IsFocused)
        {
            return;
        }

        const double scrollAmount = 60;
        double maximumOffset = Math.Max(
            0,
            GameInfoScrollViewer.Extent.Height - GameInfoScrollViewer.Viewport.Height);
        double offset = GameInfoScrollViewer.Offset.Y;

        if (e.Key == Key.Down)
        {
            offset = Math.Min(maximumOffset, offset + scrollAmount);
        }
        else if (e.Key == Key.Up)
        {
            offset = Math.Max(0, offset - scrollAmount);
        }
        else
        {
            return;
        }

        GameInfoScrollViewer.Offset = new Avalonia.Point(GameInfoScrollViewer.Offset.X, offset);
        e.Handled = true;
    }

    public void ScrollByRightThumb(short axis)
    {
        const int deadzone = 7849;
        if (axis >= -deadzone && axis <= deadzone)
        {
            return;
        }

        double maximumOffset = Math.Max(
            0,
            GameInfoScrollViewer.Extent.Height - GameInfoScrollViewer.Viewport.Height);
        double scrollDelta = -(axis / (double)short.MaxValue) * 50;
        double offset = Math.Clamp(GameInfoScrollViewer.Offset.Y + scrollDelta, 0, maximumOffset);
        GameInfoScrollViewer.Offset = new Avalonia.Point(GameInfoScrollViewer.Offset.X, offset);
    }

    private async void OnLaunchClick(object? sender, RoutedEventArgs e)
        => await LaunchCurrentGameAsync();

    public async Task LaunchCurrentGameAsync()
    {
        try
        {
            XemuBackend backend = App.Services.GetRequiredService<XemuBackend>();
            if (!await backend.IsInstalledAsync())
            {
                PageStatusText.Text = "Install Xemu before launching a game.";
                return;
            }

            PageStatusText.Text = $"Launching {_game.Name}...";
            await backend.LaunchGameAsync(_game);
            PageStatusText.Text = $"Xemu launched for {_game.Name}.";
        }
        catch (Exception ex)
        {
            Logger.Error<XemuGameInfoPage>($"Could not launch {_game.Name}.");
            Logger.LogExceptionDetails<XemuGameInfoPage>(ex);
            PageStatusText.Text = $"Could not launch {_game.Name}: {ex.Message}";
        }
    }

    private void OnSettingsClick(object? sender, RoutedEventArgs e)
        => (_openPerGameSettings ?? OpenCurrentGameSettings)();

    public void OpenCurrentGameSettings() => App.Services.GetRequiredService<NavigationService>().NavigateToPerGameSettings(_game);

    private void OnOpenFolderClick(object? sender, RoutedEventArgs e) => OpenGameFolder();

    public void OpenGameFolder()
    {
        string? folder = Path.GetDirectoryName(_game.FilePath);
        if (folder == null || !Directory.Exists(folder))
        {
            PageStatusText.Text = "The game folder could not be found.";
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
            Logger.Error<XemuGameInfoPage>("Could not open the game folder.");
            Logger.LogExceptionDetails<XemuGameInfoPage>(ex);
            PageStatusText.Text = $"Could not open the game folder: {ex.Message}";
        }
    }

    private async void OnRenameClick(object? sender, RoutedEventArgs e)
    {
        string newName = RenameTextBox.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(newName))
        {
            PageStatusText.Text = "Enter a new game title.";
            return;
        }

        if (await _renameGame(_game, newName))
        {
            GameNameText.Text = _game.Name;
            RenameTextBox.Text = _game.Name;
            UpdateGameDetails();
            PageStatusText.Text = $"Renamed game to {_game.Name}.";
        }
        else
        {
            PageStatusText.Text = "Could not rename this game. Return to the Library for details.";
        }
    }

    private void UpdateGameDetails()
    {
        GameNameText.Text = _game.Name;
        GameIdTextBox.Text = !string.IsNullOrWhiteSpace(_game.Tag)
            ? _game.Tag
            : _game.TitleId ?? string.Empty;
        GameDetailsText.Text = string.Join(Environment.NewLine, new[]
        {
            _game.CompatibilityStatus == null ? null : $"Compatibility: {_game.CompatibilityStatus}",
            string.IsNullOrWhiteSpace(_game.TitleId) ? null : $"Title ID: {_game.TitleId}",
            string.IsNullOrWhiteSpace(_game.Tag) ? null : $"XDB Tag: {_game.Tag}",
            _game.PlaytimeDisplay.Length == 0 ? "Playtime: None recorded" : _game.PlaytimeDisplay, $"Last played: {_game.LastPlayed?.ToString("g") ?? "Never"}",
            $"File: {_game.FilePath}"
        }.Where(value => value != null));
        UpdateCatalogDetails();
    }

    private async Task LoadLocalCatalogAsync()
    {
        try
        {
            _catalog = await EnsureCatalogLoadedAsync();
            UpdateCatalogDetails();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            Logger.Error<XemuGameInfoPage>("Could not load the bundled local game catalog.");
            Logger.LogExceptionDetails<XemuGameInfoPage>(ex);
            CatalogSearchStatusText.Text = $"Could not load local game catalog: {ex.Message}";
        }
    }

    private Task<XboxGameCatalog> EnsureCatalogLoadedAsync()
        => _catalogLoadTask ??= LoadCatalogAsync();

    private async Task<XboxGameCatalog> LoadCatalogAsync()
    {
        _developmentCatalogPath = FindDevelopmentCatalogPath();
        if (_developmentCatalogPath != null)
        {
            return await XboxGameCatalog.LoadFromFileAsync(_developmentCatalogPath);
        }

        _userCatalogPath = Path.Combine(XemuAppDataPaths.RootDirectory, "xboxd_user_entries.json");
        XboxGameCatalog catalog = await XboxGameCatalogDatabase.LoadAsync();
        IReadOnlyList<XboxGameCatalogEntry> savedEntries =
            await XboxGameCatalog.LoadSavedEntriesAsync(_userCatalogPath);
        catalog.MergeSavedEntries(savedEntries);
        return catalog;
    }

    private static string? FindDevelopmentCatalogPath()
    {
        string baseDirectory = Path.GetFullPath(AppContext.BaseDirectory);
        string buildOutputMarker = string.Join(
            Path.DirectorySeparatorChar,
            "source",
            "XemuXManager",
            "bin",
            string.Empty);
        if (!baseDirectory.Contains(buildOutputMarker, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        DirectoryInfo? directory = new DirectoryInfo(baseDirectory);
        while (directory != null)
        {
            string candidate = Path.Combine(
                directory.FullName,
                "source",
                "XemuXManager.Database",
                "xboxd_final.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }

    private async void OnCatalogSearchClick(object? sender, RoutedEventArgs e)
    {
        if (_isCatalogSearchInProgress)
        {
            return;
        }

        string query = CatalogSearchTextBox.Text?.Trim() ?? string.Empty;
        if (query.Length == 0)
        {
            CatalogSearchStatusText.Text = "Enter a game title or description to search.";
            CatalogSearchTextBox.Focus();
            return;
        }

        _isCatalogSearchInProgress = true;
        try
        {
            _catalog = await EnsureCatalogLoadedAsync();
            IReadOnlyList<XboxGameCatalogEntry> matches = _catalog.Search(query);
            _selectedCatalogEntry = null;
            KeepCatalogInfoButton.IsVisible = false;
            CatalogSearchResultsList.SelectedItem = null;
            CatalogSearchResultsList.ItemsSource = matches;
            CatalogSearchResultsList.IsVisible = matches.Count > 0;
            CatalogSearchStatusText.Text = matches.Count == 0
                ? "No local catalog records matched that search."
                : $"Found {matches.Count} local catalog record(s). Select one to view details.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            Logger.Error<XemuGameInfoPage>($"Could not search the local game catalog for '{query}'.");
            Logger.LogExceptionDetails<XemuGameInfoPage>(ex);
            CatalogSearchStatusText.Text = $"Could not search the local game catalog: {ex.Message}";
        }
        finally
        {
            _isCatalogSearchInProgress = false;
        }
    }

    private void OnCatalogSearchSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (CatalogSearchResultsList.SelectedItem is XboxGameCatalogEntry entry)
        {
            _selectedCatalogEntry = entry;
            DisplayCatalogEntry(entry);
            KeepCatalogInfoButton.Content = "Keep This Info";
            KeepCatalogInfoButton.IsEnabled = true;
            KeepCatalogInfoButton.IsVisible = true;
            CatalogSearchStatusText.Text =
                "Select Keep This Info to apply available identifiers to Game Details and save the match.";
        }
    }

    private async void OnKeepCatalogInfoClick(object? sender, RoutedEventArgs e)
    {
        if (_isCatalogSaveInProgress || _catalog == null || _selectedCatalogEntry == null)
        {
            return;
        }

        _isCatalogSaveInProgress = true;
        KeepCatalogInfoButton.IsEnabled = false;
        try
        {
            XboxGameCatalogEntry selectedEntry = _selectedCatalogEntry;
            XboxGameCatalogEntry savedEntry = XboxGameCatalog.CreateSavedEntry(
                selectedEntry,
                _game.TitleId,
                _game.Tag,
                _game.Name);

            if (_developmentCatalogPath != null)
            {
                await _catalog.SaveUpdatedEntryAsync(
                    _developmentCatalogPath,
                    selectedEntry,
                    savedEntry);
            }
            else
            {
                _userCatalogPath ??= Path.Combine(XemuAppDataPaths.RootDirectory, "xboxd_user_entries.json");
                await XboxGameCatalog.SaveUserEntryAsync(_userCatalogPath, savedEntry);
                _catalog.MergeSavedEntries([savedEntry]);
            }

            if (string.IsNullOrWhiteSpace(_game.TitleId) && !string.IsNullOrWhiteSpace(savedEntry.TitleId))
            {
                _game.TitleId = savedEntry.TitleId;
            }

            if (string.IsNullOrWhiteSpace(_game.Tag) && !string.IsNullOrWhiteSpace(savedEntry.Tag))
            {
                _game.Tag = savedEntry.Tag;
            }

            UpdateGameDetails();
            bool hasGameIdentifiers =
                !string.IsNullOrWhiteSpace(_game.TitleId) || !string.IsNullOrWhiteSpace(_game.Tag);
            bool gameDetailsSaved = !hasGameIdentifiers
                                    || App.Services.GetRequiredService<XemuLibraryPageViewModel>().SaveGameInfo(_game);

            _selectedCatalogEntry =
                _catalog.FindMatch(savedEntry.TitleId, savedEntry.Tag, _game.Name) ?? savedEntry;
            DisplayCatalogEntry(_selectedCatalogEntry);
            KeepCatalogInfoButton.IsVisible = true;
            KeepCatalogInfoButton.Content = gameDetailsSaved ? "Saved" : "Retry Save";
            KeepCatalogInfoButton.IsEnabled = !gameDetailsSaved;

            if (!gameDetailsSaved)
            {
                CatalogSearchStatusText.Text =
                    "Catalog match saved, but the updated Game Details could not be saved to the library.";
            }
            else if (!hasGameIdentifiers)
            {
                CatalogSearchStatusText.Text =
                    "Catalog match saved, but it contains no Title ID or XDB tag to add to Game Details.";
            }
            else if (_developmentCatalogPath != null)
            {
                CatalogSearchStatusText.Text =
                    "Saved to xboxd_final.json. Game Details updated and saved; future catalog builds will include this match.";
            }
            else
            {
                CatalogSearchStatusText.Text =
                    "Saved this game record to your user catalog. Game Details updated and saved.";
            }
        }
        catch (Exception ex) when (ex is IOException
                                       or UnauthorizedAccessException
                                       or System.Text.Json.JsonException
                                       or InvalidDataException
                                       or InvalidOperationException
                                       or ArgumentException)
        {
            Logger.Error<XemuGameInfoPage>($"Could not save the selected catalog record for '{_game.Name}'.");
            Logger.LogExceptionDetails<XemuGameInfoPage>(ex);
            CatalogSearchStatusText.Text = $"Could not save this catalog record: {ex.Message}";
            KeepCatalogInfoButton.IsEnabled = true;
        }
        finally
        {
            _isCatalogSaveInProgress = false;
        }
    }

    private void UpdateCatalogDetails()
    {
        if (_catalog == null)
        {
            return;
        }

        XboxGameCatalogEntry? entry = _catalog.FindMatch(_game.TitleId, _game.Tag, _game.Name);
        if (entry == null)
        {
            _selectedCatalogEntry = null;
            KeepCatalogInfoButton.IsVisible = false;
            CatalogDetailsPanel.IsVisible = false;
            CatalogSummaryText.Text = string.Empty;
            CatalogMetadataText.Text = string.Empty;
            CatalogSearchStatusText.Text = "No exact catalog match. Search by game title or description.";
            return;
        }

        _selectedCatalogEntry = null;
        KeepCatalogInfoButton.IsVisible = false;
        DisplayCatalogEntry(entry);
        CatalogSearchStatusText.Text = "Matched game in the bundled local catalog.";
    }

    private void DisplayCatalogEntry(XboxGameCatalogEntry entry)
    {
        CatalogSummaryText.Text = entry.Summary ?? string.Empty;
        CatalogSummaryText.IsVisible = !string.IsNullOrWhiteSpace(entry.Summary);
        string[] fields = new string?[]
            {
                FormatCatalogField("Title ID", entry.TitleId), FormatCatalogField("XDB Tag", entry.Tag), FormatCatalogField("Game modes", entry.GameModes),
                FormatCatalogField("Genres", entry.Genres), FormatCatalogField("Themes", entry.Themes),
                FormatCatalogField("Player perspectives", entry.PlayerPerspectives), FormatCatalogField("Multiplayer", entry.MultiplayerModes),
                FormatCatalogField("Companies", entry.InvolvedCompanies), FormatCatalogField("Franchises", entry.Franchises),
                FormatCatalogField("Age ratings", entry.AgeRatings), FormatCatalogField("Collections", entry.Collections),
                FormatCatalogField("Catalog slug", entry.Slug)
            }
            .Where(field => !string.IsNullOrWhiteSpace(field))
            .Select(field => field!)
            .ToArray();

        CatalogMetadataText.Text = string.Join(Environment.NewLine, fields);
        CatalogMetadataText.IsVisible = fields.Length > 0;
        CatalogDetailsPanel.IsVisible = CatalogSummaryText.IsVisible || CatalogMetadataText.IsVisible;
    }

    private static string? FormatCatalogField(string label, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string formatted = value.Trim().Trim('"').Replace("\"\"", ", ", StringComparison.Ordinal);
        return $"{label}: {formatted}";
    }

    private void SetFrontArtwork(string? path, bool refresh = false)
    {
        if (!refresh && string.Equals(path, _frontArtPath, StringComparison.OrdinalIgnoreCase))
        {
            FrontArtPlaceholder.IsVisible = string.IsNullOrWhiteSpace(path) || !File.Exists(path);
            return;
        }

        _frontArtBitmap?.Dispose();
        _frontArtBitmap = null;
        _frontArtPath = path;
        FrontGameArt.Source = null;
        FrontArtPlaceholder.IsVisible = true;

        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            try
            {
                _frontArtBitmap = new Bitmap(path);
                FrontGameArt.Source = _frontArtBitmap;
                FrontArtPlaceholder.IsVisible = false;
            }
            catch (Exception ex)
            {
                Logger.Warning<XemuGameInfoPage>($"Could not load artwork file '{path}'.");
                Logger.LogExceptionDetails<XemuGameInfoPage>(ex);
            }
        }
    }

    private async Task LoadBackArtworkAsync()
    {
        string? tag = _game.Tag;
        if (string.IsNullOrWhiteSpace(tag))
        {
            SetBackArtwork(null);
            return;
        }

        if (_backArtworkAttempted)
        {
            return;
        }

        _backArtworkAttempted = true;
        string? localPath = await XemuArtworkService.GetBackCoverPathAsync(_game, _metadata.CoversDir);
        SetBackArtwork(localPath);
    }

    private void SetBackArtwork(string? path)
    {
        if (string.Equals(path, _backArtPath, StringComparison.OrdinalIgnoreCase))
        {
            BackArtPlaceholder.IsVisible = string.IsNullOrWhiteSpace(path) || !File.Exists(path);
            return;
        }

        _backArtBitmap?.Dispose();
        _backArtBitmap = null;
        _backArtPath = path;
        BackGameArt.Source = null;
        BackArtPlaceholder.IsVisible = true;

        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            try
            {
                _backArtBitmap = new Bitmap(path);
                BackGameArt.Source = _backArtBitmap;
                BackArtPlaceholder.IsVisible = false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Logger.Warning<XemuGameInfoPage>($"Could not load back-cover artwork file '{path}'.");
                Logger.LogExceptionDetails<XemuGameInfoPage>(ex);
            }
        }
    }
}