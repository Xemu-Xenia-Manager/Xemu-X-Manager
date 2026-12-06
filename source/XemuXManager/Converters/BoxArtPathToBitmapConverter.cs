using System.Globalization;
using System.IO;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using XemuXManager.Logging;

namespace XemuXManager.Converters;

public sealed class BoxArtPathToBitmapConverter : IValueConverter
{
    private static readonly Lazy<Bitmap> PlaceholderBitmap = new Lazy<Bitmap>(
        () => new Bitmap(AssetLoader.Open(new Uri(
            "avares://XemuXManager/Assets/Xbox-Logo-2001-2005-300x300.png"))));

    private readonly Dictionary<string, CachedBitmap> _bitmaps = new Dictionary<string, CachedBitmap>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FileVersion> _failedPaths = new Dictionary<string, FileVersion>(StringComparer.OrdinalIgnoreCase);

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return PlaceholderBitmap.Value;
        }

        FileInfo file = new FileInfo(path);
        FileVersion version = new FileVersion(file.LastWriteTimeUtc, file.Length);
        if (_bitmaps.TryGetValue(path, out CachedBitmap? cachedBitmap))
        {
            if (cachedBitmap.Version == version)
            {
                return cachedBitmap.Bitmap;
            }
        }

        if (_failedPaths.TryGetValue(path, out FileVersion failedVersion)
            && failedVersion == version)
        {
            return cachedBitmap?.Bitmap ?? PlaceholderBitmap.Value;
        }

        try
        {
            Bitmap bitmap = new Bitmap(path);
            if (cachedBitmap != null)
            {
                cachedBitmap.Bitmap.Dispose();
            }

            _bitmaps[path] = new CachedBitmap(version, bitmap);
            _failedPaths.Remove(path);
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _failedPaths[path] = version;
            Logger.Warning<BoxArtPathToBitmapConverter>($"Could not load game artwork from '{path}'.");
            Logger.LogExceptionDetails<BoxArtPathToBitmapConverter>(ex);
            return cachedBitmap?.Bitmap ?? PlaceholderBitmap.Value;
        }
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();

    private sealed record CachedBitmap(FileVersion Version, Bitmap Bitmap);

    private readonly record struct FileVersion(DateTime LastWriteTime, long Length);
}