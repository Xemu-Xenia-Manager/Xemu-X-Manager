using System.Collections.ObjectModel;
using System.Text.Json;
using XemuXManager.Logging;
using XemuXManager.Xemu;

namespace XemuXManager.ViewModels.Pages;

public sealed class XemuDashboardPageViewModel
{
    private const int RecentGamesLimit = 8;
    private readonly XemuBackend _backend;
    private readonly XemuMetadata _metadata = new XemuMetadata();
    private readonly List<GameEntry> _libraryGames = new List<GameEntry>();
    private bool _hasLoadedLibrary;
    private bool _metadataLoaded;

    public ObservableCollection<GameEntry> RecentGames { get; } = new ObservableCollection<GameEntry>();

    public string StatusMessage { get; private set; } = "";

    public XemuDashboardPageViewModel(XemuBackend backend)
    {
        _backend = backend;
        _metadata.Initialize(XemuAppDataPaths.CoversDirectory);
    }

    public async Task LoadAsync()
    {
        List<string> warnings = new List<string>();
        Directory.CreateDirectory(XemuAppDataPaths.RootDirectory);

        List<string> folders = await LoadGameFoldersAsync();
        HashSet<string> excludedPaths = LoadExcludedGamePaths(warnings);
        List<GameEntry> games = new List<GameEntry>();
        foreach (string folder in folders)
        {
            games.AddRange(await _backend.ScanLibraryAsync(folder));
        }

        List<GameEntry> uniqueGames = games
            .GroupBy(game => Path.GetFullPath(game.FilePath), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .Where(game => !excludedPaths.Contains(XemuLibraryState.NormalizeGamePath(game.FilePath)))
            .ToList();
        _libraryGames.Clear();
        _libraryGames.AddRange(uniqueGames);
        await _backend.AttachPlaytimeAsync(_libraryGames);
        await UpdateRecentGamesAsync(warnings);
        _hasLoadedLibrary = true;
    }

    public async Task RefreshAsync()
    {
        if (!_hasLoadedLibrary)
        {
            await LoadAsync();
            return;
        }

        await _backend.AttachPlaytimeAsync(_libraryGames);
        await UpdateRecentGamesAsync(new List<string>());
    }

    private async Task UpdateRecentGamesAsync(List<string> warnings)
    {
        RecentGames.Clear();

        Dictionary<string, XemuLibraryPageViewModel.SavedGameInfo> savedGameInfo;
        try
        {
            savedGameInfo = XemuLibraryPageViewModel.LoadSavedGameInfo();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Logger.Error<XemuDashboardPageViewModel>("Could not load saved Xemu game metadata.");
            Logger.LogExceptionDetails<XemuDashboardPageViewModel>(ex);
            savedGameInfo = new Dictionary<string, XemuLibraryPageViewModel.SavedGameInfo>(
                StringComparer.OrdinalIgnoreCase);
            warnings.Add("Saved game details could not be loaded.");
        }

        if (!_metadataLoaded)
        {
            await _metadata.LoadAsync();
            _metadataLoaded = true;
        }

        IReadOnlyList<GameEntry> recentGames = XemuLibraryState.GetRecentlyPlayed(_libraryGames, RecentGamesLimit);
        foreach (GameEntry game in recentGames)
        {
            game.Metadata = _metadata;
            (string? rating, string? titleId) = _metadata.GetCompatibility(game.Name);
            game.CompatibilityStatus = rating;
            game.TitleId = titleId;
            game.Tag = titleId == null ? null : _metadata.GetTagFromTitleId(titleId);

            if (savedGameInfo.TryGetValue(Path.GetFullPath(game.FilePath), out XemuLibraryPageViewModel.SavedGameInfo? savedInfo))
            {
                game.TitleId = savedInfo.TitleId ?? game.TitleId;
                game.Tag = savedInfo.Tag ?? game.Tag;
                game.CompatibilityStatus = savedInfo.CompatibilityStatus ?? game.CompatibilityStatus;
            }

            game.BoxArtPath = _metadata.GetBoxArtPath(game.TitleId ?? game.Tag ?? game.Name)
                              ?? _metadata.GetBoxArtPath(game.Name);
            RecentGames.Add(game);
        }

        StatusMessage = RecentGames.Count == 0
            ? "No recently played games yet. Launch a game from your library and it will appear here."
            : $"Showing your {RecentGames.Count} most recently played game(s).";
        if (warnings.Count > 0)
        {
            StatusMessage = $"{StatusMessage} {string.Join(" ", warnings)}";
        }
    }

    private static async Task<List<string>> LoadGameFoldersAsync()
    {
        string path = Path.Combine(XemuAppDataPaths.RootDirectory, "library-folders.json");
        if (!File.Exists(path))
        {
            return new List<string>();
        }

        List<string>? savedFolders = JsonSerializer.Deserialize<List<string>>(await File.ReadAllTextAsync(path));
        return savedFolders?
                   .Where(Directory.Exists)
                   .Distinct(StringComparer.OrdinalIgnoreCase)
                   .ToList()
               ?? new List<string>();
    }

    private static HashSet<string> LoadExcludedGamePaths(List<string> warnings)
    {
        string path = Path.Combine(XemuAppDataPaths.RootDirectory, "library-state.json");
        if (!File.Exists(path))
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            using JsonDocument state = JsonDocument.Parse(File.ReadAllText(path));
            return XemuLibraryState.ReadExcludedGamePaths(state.RootElement);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Logger.Error<XemuDashboardPageViewModel>("Could not load saved Xemu library state.");
            Logger.LogExceptionDetails<XemuDashboardPageViewModel>(ex);
            warnings.Add("Saved library state could not be loaded; excluded games may appear.");
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }
}