using System.Text.Json;
using XemuXManager.Logging;
using XemuXManager.Xemu;

namespace XemuXManager.Services;

public sealed class XemuLibraryDisplaySettings
{
    public const double MinimumZoom = 0.25;
    public const double MaximumZoom = 3.0;

    private readonly SemaphoreSlim _loadLock = new SemaphoreSlim(1, 1);
    private readonly SemaphoreSlim _saveLock = new SemaphoreSlim(1, 1);
    private bool _isLoaded;

    public double ZoomLevel { get; private set; } = 1;
    public bool HasSavedZoom { get; private set; }
    public string? LoadWarning { get; private set; }

    public event EventHandler? ZoomLevelChanged;

    public async Task LoadAsync()
    {
        if (_isLoaded)
        {
            return;
        }

        await _loadLock.WaitAsync();
        try
        {
            if (_isLoaded)
            {
                return;
            }

            string path = GetSettingsPath();
            if (File.Exists(path))
            {
                try
                {
                    using JsonDocument document = JsonDocument.Parse(await File.ReadAllTextAsync(path));
                    if (document.RootElement.TryGetProperty("Zoom", out JsonElement zoom)
                        && zoom.ValueKind == JsonValueKind.Number
                        && double.IsFinite(zoom.GetDouble()))
                    {
                        SetZoomLevel(Math.Clamp(zoom.GetDouble(), MinimumZoom, MaximumZoom));
                        HasSavedZoom = true;
                    }
                    else
                    {
                        throw new JsonException("Saved library zoom is missing or invalid.");
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    Logger.Warning<XemuLibraryDisplaySettings>("Could not load saved Xemu library display settings.");
                    Logger.LogExceptionDetails<XemuLibraryDisplaySettings>(ex);
                    LoadWarning = "Saved UI zoom could not be loaded.";
                }
            }

            _isLoaded = true;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    public void SetZoomLevel(double zoomLevel)
    {
        if (!double.IsFinite(zoomLevel) || zoomLevel < MinimumZoom || zoomLevel > MaximumZoom)
        {
            throw new ArgumentOutOfRangeException(nameof(zoomLevel));
        }

        if (ZoomLevel == zoomLevel)
        {
            return;
        }

        ZoomLevel = zoomLevel;
        ZoomLevelChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task SaveAsync()
    {
        await _saveLock.WaitAsync();
        try
        {
            Directory.CreateDirectory(XemuAppDataPaths.RootDirectory);
            string serialized = JsonSerializer.Serialize(new
            {
                Zoom = ZoomLevel
            }, new JsonSerializerOptions
            {
                WriteIndented = true
            });
            await File.WriteAllTextAsync(GetSettingsPath(), serialized);
            HasSavedZoom = true;
        }
        finally
        {
            _saveLock.Release();
        }
    }

    private static string GetSettingsPath()
        => Path.Combine(XemuAppDataPaths.RootDirectory, "library-display.json");
}