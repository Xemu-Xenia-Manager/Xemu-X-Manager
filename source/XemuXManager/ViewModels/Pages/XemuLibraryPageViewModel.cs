using System.Text.Json;
using XemuXManager.Logging;
using XemuXManager.Views.Pages;
using XemuXManager.Xemu;

namespace XemuXManager.ViewModels.Pages;

public sealed class XemuLibraryPageViewModel
{
    public static Dictionary<string, SavedGameInfo> LoadSavedGameInfo()
    {
        string path = GetSavedGameInfoPath();
        if (!File.Exists(path))
        {
            return new Dictionary<string, SavedGameInfo>(StringComparer.OrdinalIgnoreCase);
        }

        Dictionary<string, SavedGameInfo> saved = JsonSerializer.Deserialize<Dictionary<string, SavedGameInfo>>(
                                                      File.ReadAllText(path))
                                                  ?? new Dictionary<string, SavedGameInfo>();
        return new Dictionary<string, SavedGameInfo>(saved, StringComparer.OrdinalIgnoreCase);
    }

    public void SaveGameInfo()
    {
        GameEntry? game = PerGameSettingsContext.CurrentGame;
        if (game != null)
        {
            SaveGameInfo(game);
        }
    }

    public bool SaveGameInfo(GameEntry game)
    {
        try
        {
            Directory.CreateDirectory(XemuAppDataPaths.RootDirectory);
            string path = GetSavedGameInfoPath();
            Dictionary<string, SavedGameInfo> saved = LoadSavedGameInfo();
            saved[Path.GetFullPath(game.FilePath)] = new SavedGameInfo(
                game.Name,
                game.TitleId,
                game.Tag,
                game.CompatibilityStatus);
            File.WriteAllText(path, JsonSerializer.Serialize(saved, new JsonSerializerOptions
            {
                WriteIndented = true
            }));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Logger.Error<XemuLibraryPageViewModel>("Could not save Xemu game metadata.");
            Logger.LogExceptionDetails<XemuLibraryPageViewModel>(ex);
            return false;
        }
    }

    private static string GetSavedGameInfoPath()
        => Path.Combine(XemuAppDataPaths.RootDirectory, "game-info.json");

    public sealed record SavedGameInfo(string Name, string? TitleId, string? Tag, string? CompatibilityStatus);
}