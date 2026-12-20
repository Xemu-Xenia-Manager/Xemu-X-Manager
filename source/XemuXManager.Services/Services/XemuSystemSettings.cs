using System.Text.Json;
using XemuXManager.Logging;
using XemuXManager.Xemu;

namespace XemuXManager.Services;

public sealed class XemuSystemSettings
{
    private readonly string _settingsPath;
    private readonly SemaphoreSlim _saveLock = new SemaphoreSlim(1, 1);

    public bool StartBigScreenOnStartup { get; private set; }

    public XemuSystemSettings(string? settingsPath = null)
    {
        _settingsPath = settingsPath ?? GetSettingsPath();
        Load();
    }

    public async Task SetStartBigScreenOnStartupAsync(bool enabled)
    {
        await _saveLock.WaitAsync();
        try
        {
            if (StartBigScreenOnStartup == enabled)
            {
                return;
            }

            string? directory = Path.GetDirectoryName(_settingsPath);
            if (directory != null)
            {
                Directory.CreateDirectory(directory);
            }

            string serialized = JsonSerializer.Serialize(new
            {
                StartBigScreenOnStartup = enabled
            }, new JsonSerializerOptions
            {
                WriteIndented = true
            });
            await File.WriteAllTextAsync(_settingsPath, serialized);
            StartBigScreenOnStartup = enabled;
        }
        finally
        {
            _saveLock.Release();
        }
    }

    private void Load()
    {
        if (!File.Exists(_settingsPath))
        {
            return;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(_settingsPath));
            if (document.RootElement.TryGetProperty("StartBigScreenOnStartup", out JsonElement value)
                && (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False))
            {
                StartBigScreenOnStartup = value.GetBoolean();
                return;
            }

            throw new JsonException("Saved system settings are missing a valid Big Screen startup preference.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Logger.Warning<XemuSystemSettings>("Could not load saved Xemu X Manager system settings; using defaults.");
            Logger.LogExceptionDetails<XemuSystemSettings>(ex);
        }
    }

    private static string GetSettingsPath()
        => Path.Combine(XemuAppDataPaths.RootDirectory, "system-settings.json");
}