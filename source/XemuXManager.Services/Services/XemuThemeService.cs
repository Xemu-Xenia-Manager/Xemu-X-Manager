using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using FluentAvalonia.Styling;
using XemuXManager.Logging;
using XemuXManager.Xemu;

namespace XemuXManager.Services;

public enum XemuTheme
{
    System,
    Light,
    Dark,
    Amoled,
    Steam,
    OGXBOX
}

public sealed class XemuThemeService
{
    private readonly Dictionary<XemuTheme, ResourceDictionary> _loadedDictionaries = new Dictionary<XemuTheme, ResourceDictionary>();
    private readonly FluentAvaloniaTheme _fluentTheme;
    private ResourceDictionary? _activeDictionary;

    public XemuTheme CurrentTheme { get; private set; }

    public XemuThemeService()
    {
        _fluentTheme = Application.Current?.Styles.OfType<FluentAvaloniaTheme>().FirstOrDefault()
                       ?? throw new InvalidOperationException("FluentAvaloniaTheme is required to apply Xemu X Manager themes.");
        CurrentTheme = LoadSavedTheme();
        ApplyTheme(CurrentTheme);
    }

    public async Task SetThemeAsync(XemuTheme theme)
    {
        if (!Enum.IsDefined(typeof(XemuTheme), theme))
        {
            throw new ArgumentOutOfRangeException(nameof(theme));
        }

        string path = GetSettingsPath();
        Directory.CreateDirectory(XemuAppDataPaths.RootDirectory);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new
        {
            Theme = theme.ToString()
        }));
        ApplyTheme(theme);
        CurrentTheme = theme;
        Logger.Info<XemuThemeService>($"Applied {theme} theme.");
    }

    private static XemuTheme LoadSavedTheme()
    {
        string path = GetSettingsPath();
        if (!File.Exists(path))
        {
            return XemuTheme.Light;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.TryGetProperty("Theme", out JsonElement value)
                && value.ValueKind == JsonValueKind.String
                && Enum.TryParse(value.GetString(), true, out XemuTheme theme)
                && Enum.IsDefined(typeof(XemuTheme), theme))
            {
                return theme;
            }

            throw new JsonException("Saved theme is missing or invalid.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Logger.Warning<XemuThemeService>("Could not load the saved Xemu X Manager theme; using Light.");
            Logger.LogExceptionDetails<XemuThemeService>(ex);
            return XemuTheme.Light;
        }
    }

    private void ApplyTheme(XemuTheme theme)
    {
        ResourceDictionary? nextDictionary = theme == XemuTheme.System
            ? null
            : GetThemeDictionary(theme);

        if (_activeDictionary != null)
        {
            Application.Current!.Resources.MergedDictionaries.Remove(_activeDictionary);
            _activeDictionary = null;
        }

        if (nextDictionary != null)
        {
            Application.Current!.Resources.MergedDictionaries.Add(nextDictionary);
            _activeDictionary = nextDictionary;
        }

        if (theme == XemuTheme.System)
        {
            _fluentTheme.PreferSystemTheme = true;
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            return;
        }

        _fluentTheme.PreferSystemTheme = false;
        ThemeVariant targetVariant = theme == XemuTheme.Light ? ThemeVariant.Light : ThemeVariant.Dark;
        if (Application.Current!.RequestedThemeVariant == targetVariant)
        {
            Application.Current.RequestedThemeVariant = targetVariant == ThemeVariant.Light
                ? ThemeVariant.Dark
                : ThemeVariant.Light;
        }

        Application.Current.RequestedThemeVariant = targetVariant;
    }

    private ResourceDictionary GetThemeDictionary(XemuTheme theme)
    {
        if (_loadedDictionaries.TryGetValue(theme, out ResourceDictionary? dictionary))
        {
            return dictionary;
        }

        string fileName = theme switch
        {
            XemuTheme.Amoled => "Amoled",
            XemuTheme.Dark => "Dark",
            XemuTheme.Steam => "Steam",
            XemuTheme.OGXBOX => "OGXBOX",
            _ => "Light"
        };
        string resourcePath = $"avares://XemuXManager.Services/Resources/Themes/{fileName}.axaml";
        dictionary = (ResourceDictionary)AvaloniaXamlLoader.Load(new Uri(resourcePath));
        _loadedDictionaries.Add(theme, dictionary);
        return dictionary;
    }

    private static string GetSettingsPath()
        => Path.Combine(XemuAppDataPaths.RootDirectory, "appearance.json");
}