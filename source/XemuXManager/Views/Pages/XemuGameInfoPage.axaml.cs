using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using XemuXManager.Database;
using XemuXManager.Database.Models.Xbox;
using XemuXManager.Logging;
using XemuXManager.Services;
using XemuXManager.Xemu;

namespace XemuXManager.Views.Pages;

public partial class XemuGameInfoPage : UserControl
{
    private GameEntry _game = null!;
    private Action _goBack = null!;
    private Func<GameEntry, string, Task<bool>> _renameGame = null!;
    private Action? _openPerGameSettings;

    private readonly XboxDescriptionMatchStore _descriptionMatchStore = new XboxDescriptionMatchStore(
        Path.Combine(XemuAppDataPaths.RootDirectory, "xbox_description_matches.json"));

    private readonly XemuMetadata _metadata = new XemuMetadata();
    private Bitmap? _frontArtBitmap;
    private Bitmap? _backArtBitmap;
    private XboxDescriptionCatalog? _descriptionCatalog;
    private string? _frontArtPath;
    private string? _backArtPath;
    private bool _isDescriptionSearchInProgress;
    private bool _backArtworkAttempted;
    private bool _focusRenameOnAttach;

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
        _ = LoadGameDescriptionAsync();
        SetFrontArtwork(_game.BoxArtPath);
        _ = LoadBackArtworkAsync();
    }

    private void OnGamePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GameEntry.BoxArtPath))
        {
            SetFrontArtwork(_game.BoxArtPath);
        }
        else if (e.PropertyName == nameof(GameEntry.Name))
        {
            GameNameText.Text = _game.Name;
            RenameTextBox.Text = _game.Name;
            UpdateGameDetails();
            _ = LoadGameDescriptionAsync();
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

        if (ReferenceEquals(textBox, DescriptionSearchTextBox))
        {
            DescriptionSearchTextBox.SelectAll();
            return true;
        }

        return false;
    }

    public void FocusLaunchButton() => LaunchButton.Focus();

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
        GameDetailsText.Text = string.Join(Environment.NewLine, new[]
        {
            _game.CompatibilityStatus == null ? null : $"Compatibility: {_game.CompatibilityStatus}",
            _game.TitleId == null ? null : $"Title ID: {_game.TitleId}", _game.Tag == null ? null : $"XDB Tag: {_game.Tag}",
            _game.PlaytimeDisplay.Length == 0 ? "Playtime: None recorded" : _game.PlaytimeDisplay, $"Last played: {_game.LastPlayed?.ToString("g") ?? "Never"}",
            $"File: {_game.FilePath}"
        }.Where(value => value != null));
    }

    private async Task LoadGameDescriptionAsync()
    {
        try
        {
            DescriptionStatusText.Text = "Loading game information...";
            _descriptionCatalog = await XboxDescriptionDatabase.LoadAsync();

            int? savedDescriptionId = await _descriptionMatchStore.FindAsync(_game.TitleId, _game.Name);
            XboxDescription? savedDescription = savedDescriptionId.HasValue
                ? _descriptionCatalog.FindById(savedDescriptionId.Value)
                : null;
            if (savedDescription != null)
            {
                DisplayDescription(savedDescription, "Saved description match.");
                return;
            }

            IReadOnlyList<XboxDescription> matches = _descriptionCatalog.FindByTitleId(_game.TitleId);
            if (matches.Count == 0)
            {
                matches = _descriptionCatalog.FindExactNameMatches(_game.Name);
            }

            if (matches.Count == 1)
            {
                DisplayDescription(matches[0], "Matched game description.");
            }
            else if (matches.Count > 1)
            {
                ShowDescriptionCandidates(matches, "Choose the matching game description.");
            }
            else
            {
                MoreInfoText.Text = string.Empty;
                DescriptionCandidatesPanel.Children.Clear();
                DescriptionCandidatesPanel.IsVisible = false;
                DescriptionStatusText.Text = "No exact match found. Search to choose a description.";
            }
        }
        catch (Exception ex)
        {
            Logger.Error<XemuGameInfoPage>($"Could not load description data for '{_game.Name}'.");
            Logger.LogExceptionDetails<XemuGameInfoPage>(ex);
            DescriptionStatusText.Text = $"Could not load game descriptions: {ex.Message}";
        }
    }

    private async void OnSearchDescriptionsClick(object? sender, RoutedEventArgs e)
    {
        if (_isDescriptionSearchInProgress)
        {
            return;
        }

        string query = DescriptionSearchTextBox.Text?.Trim() ?? string.Empty;
        if (query.Length == 0)
        {
            DescriptionStatusText.Text = "Enter a game title to search.";
            DescriptionSearchTextBox.Focus();
            return;
        }

        _isDescriptionSearchInProgress = true;
        try
        {
            _descriptionCatalog ??= await XboxDescriptionDatabase.LoadAsync();
            IReadOnlyList<XboxDescription> matches = _descriptionCatalog.Search(query);
            if (matches.Count == 0)
            {
                DescriptionCandidatesPanel.Children.Clear();
                DescriptionCandidatesPanel.IsVisible = false;
                DescriptionStatusText.Text = "No descriptions matched that search.";
                return;
            }

            ShowDescriptionCandidates(matches, $"Select a description for “{query}”.");
        }
        catch (Exception ex)
        {
            Logger.Error<XemuGameInfoPage>($"Could not search descriptions for '{query}'.");
            Logger.LogExceptionDetails<XemuGameInfoPage>(ex);
            DescriptionStatusText.Text = $"Could not search game descriptions: {ex.Message}";
        }
        finally
        {
            _isDescriptionSearchInProgress = false;
        }
    }

    private void ShowDescriptionCandidates(
        IReadOnlyList<XboxDescription> descriptions,
        string status)
    {
        DescriptionCandidatesPanel.Children.Clear();
        foreach (XboxDescription description in descriptions)
        {
            int? releaseYear = description.ReleaseDates?
                .Select(release => release.Year)
                .FirstOrDefault(year => year.HasValue);
            string releaseYearText = releaseYear.HasValue ? $", {releaseYear.Value}" : string.Empty;
            Button candidateButton = new Button
            {
                Content = $"{description.Name ?? "Unknown title"}{releaseYearText} (IGDB ID {description.Id})",
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
            };
            candidateButton.Click += async (_, _) => await SelectDescriptionAsync(description);
            DescriptionCandidatesPanel.Children.Add(candidateButton);
        }

        DescriptionCandidatesPanel.IsVisible = descriptions.Count > 0;
        DescriptionStatusText.Text = status;
        DescriptionCandidatesPanel.Children.FirstOrDefault()?.Focus();
    }

    private async Task SelectDescriptionAsync(XboxDescription description)
    {
        try
        {
            await _descriptionMatchStore.SaveAsync(_game.TitleId, _game.Name, description.Id);
            DisplayDescription(description, "Description saved for this game.");
        }
        catch (Exception ex)
        {
            Logger.Error<XemuGameInfoPage>($"Could not save description match for '{_game.Name}'.");
            Logger.LogExceptionDetails<XemuGameInfoPage>(ex);
            DescriptionStatusText.Text = $"Could not save the selected description: {ex.Message}";
        }
    }

    private void DisplayDescription(XboxDescription description, string status)
    {
        MoreInfoText.Text = FormatDescription(description);
        DescriptionCandidatesPanel.Children.Clear();
        DescriptionCandidatesPanel.IsVisible = false;
        DescriptionStatusText.Text = status;
    }

    private static string FormatDescription(XboxDescription description)
    {
        List<string> rows = [];

        void AddRow(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                rows.Add($"{label}: {value.Trim()}");
            }
        }

        string FormatReferences(IEnumerable<XboxDescriptionReference>? references)
        {
            return references == null
                ? string.Empty
                : string.Join(", ", references.Select(reference =>
                    string.IsNullOrWhiteSpace(reference.Name)
                        ? reference.Id?.ToString(CultureInfo.InvariantCulture)
                        : reference.Name));
        }

        AddRow("IGDB ID", description.Id.ToString(CultureInfo.InvariantCulture));
        AddRow("Title", description.Name);
        AddRow("Summary", description.Summary);
        AddRow("Game Modes", FormatReferences(description.GameModes));
        AddRow("Genres", FormatReferences(description.Genres));
        AddRow("Themes", FormatReferences(description.Themes));
        AddRow("Player Perspectives", FormatReferences(description.PlayerPerspectives));
        AddRow("Franchises", FormatReferences(description.Franchises));
        AddRow("Collections", FormatReferences(description.Collections));
        AddRow("IGDB Rating", description.Rating?.ToString("0.##", CultureInfo.InvariantCulture));
        AddRow("Aggregated Rating", description.AggregatedRating?.ToString("0.##", CultureInfo.InvariantCulture));
        AddRow("IGDB Slug", description.Slug);
        AddRow("IGDB URL", description.Url);

        if (description.MultiplayerModes is { Count: > 0 })
        {
            AddRow("Multiplayer Modes", string.Join(
                Environment.NewLine,
                description.MultiplayerModes.Select(mode => JsonSerializer.Serialize(mode, new JsonSerializerOptions
                {
                    WriteIndented = true
                }))));
        }

        if (description.ReleaseDates is { Count: > 0 })
        {
            List<string> releaseDates = [];
            foreach (XboxDescriptionReleaseDate release in description.ReleaseDates)
            {
                List<string> details = [];
                if (release.Date is long epoch && epoch >= -62135596800 && epoch <= 253402300799)
                {
                    details.Add(DateTimeOffset.FromUnixTimeSeconds(epoch)
                        .ToString("d MMM yyyy", CultureInfo.InvariantCulture));
                }
                else if (release.Year.HasValue)
                {
                    details.Add(release.Year.Value.ToString(CultureInfo.InvariantCulture));
                }

                if (release.Platform.HasValue)
                {
                    details.Add(release.Platform.Value == 11
                        ? "Original Xbox"
                        : $"Platform {release.Platform.Value}");
                }

                if (!string.IsNullOrWhiteSpace(release.ReleaseRegion?.Region))
                {
                    details.Add(release.ReleaseRegion.Region);
                }

                if (details.Count > 0)
                {
                    releaseDates.Add(string.Join(" · ", details));
                }
            }

            AddRow("Release Dates", string.Join(Environment.NewLine, releaseDates));
        }

        if (description.InvolvedCompanies is { Count: > 0 })
        {
            List<string> companies = [];
            foreach (XboxDescriptionInvolvedCompany involved in description.InvolvedCompanies)
            {
                string role = involved.Developer == true && involved.Publisher == true
                    ? "Developer / Publisher"
                    : involved.Developer == true
                        ? "Developer"
                        : involved.Publisher == true
                            ? "Publisher"
                            : "Company";
                string company = FormatReferences(involved.Company == null ? null : [involved.Company]);
                if (!string.IsNullOrWhiteSpace(company))
                {
                    companies.Add($"{role}: {company}");
                }
            }

            AddRow("Involved Companies", string.Join(Environment.NewLine, companies));
        }

        if (description.Videos is { Count: > 0 })
        {
            List<string> videos = [];
            foreach (XboxDescriptionVideo video in description.Videos)
            {
                List<string> details = [];
                if (!string.IsNullOrWhiteSpace(video.Title))
                {
                    details.Add(video.Title);
                }

                if (!string.IsNullOrWhiteSpace(video.Name))
                {
                    details.Add(video.Name);
                }

                if (!string.IsNullOrWhiteSpace(video.Url))
                {
                    details.Add(video.Url);
                }

                if (!string.IsNullOrWhiteSpace(video.VideoId))
                {
                    details.Add($"Video ID: {video.VideoId}");
                }

                if (details.Count > 0)
                {
                    videos.Add(string.Join(" · ", details));
                }
            }

            AddRow("Videos", string.Join(Environment.NewLine, videos));
        }

        if (description.AgeRatings is { Count: > 0 })
        {
            List<string> ageRatings = [];
            foreach (XboxDescriptionAgeRating ageRating in description.AgeRatings)
            {
                List<string> details = [];
                if (!string.IsNullOrWhiteSpace(ageRating.Organization?.Name))
                {
                    details.Add(ageRating.Organization.Name);
                }

                if (!string.IsNullOrWhiteSpace(ageRating.RatingCategory?.Rating))
                {
                    details.Add(ageRating.RatingCategory.Rating);
                }

                if (details.Count > 0)
                {
                    ageRatings.Add(string.Join(": ", details));
                }
            }

            AddRow("Age Ratings", string.Join(Environment.NewLine, ageRatings));
        }

        if (description.AdditionalProperties is { Count: > 0 })
        {
            foreach ((string key, JsonElement value) in description.AdditionalProperties)
            {
                AddRow($"Additional Data: {key}", JsonSerializer.Serialize(value, new JsonSerializerOptions
                {
                    WriteIndented = true
                }));
            }
        }

        return string.Join($"{Environment.NewLine}{Environment.NewLine}", rows);
    }

    private void SetFrontArtwork(string? path)
    {
        if (string.Equals(path, _frontArtPath, StringComparison.OrdinalIgnoreCase))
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