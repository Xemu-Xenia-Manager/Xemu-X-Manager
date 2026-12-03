using System.Text.Json;
using XemuXManager.Logging;
using XemuXManager.Xemu;

namespace XemuXManager.Services;

public sealed class XemuWindowLayoutSettings
{
    private static readonly string SettingsPath = Path.Combine(
        XemuAppDataPaths.RootDirectory,
        "window-layout.json");

    public XemuWindowLayout? Load()
    {
        if (!File.Exists(SettingsPath))
        {
            return null;
        }

        try
        {
            XemuWindowLayout? layout = JsonSerializer.Deserialize<XemuWindowLayout>(
                File.ReadAllText(SettingsPath));
            if (layout == null
                || !double.IsFinite(layout.Width)
                || !double.IsFinite(layout.Height)
                || layout.Width <= 0
                || layout.Height <= 0)
            {
                throw new JsonException("Saved window layout is missing or invalid.");
            }

            return layout;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Logger.Warning<XemuWindowLayoutSettings>("Could not load saved window layout.");
            Logger.LogExceptionDetails<XemuWindowLayoutSettings>(ex);
            return null;
        }
    }

    public void Save(XemuWindowLayout layout)
    {
        Directory.CreateDirectory(XemuAppDataPaths.RootDirectory);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(layout, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
    }
}

public sealed record XemuWindowLayout(
    int X,
    int Y,
    double Width,
    double Height,
    bool IsMaximized);