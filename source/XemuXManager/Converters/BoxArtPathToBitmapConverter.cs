using System.Globalization;
using System.IO;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using XemuXManager.Logging;

namespace XemuXManager.Converters;

public sealed class BoxArtPathToBitmapConverter : IValueConverter
{
    private readonly Dictionary<string, CachedBitmap> _bitmaps = new Dictionary<string, CachedBitmap>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _failedPaths = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        DateTime lastWriteTime = File.GetLastWriteTimeUtc(path);
        if (_bitmaps.TryGetValue(path, out CachedBitmap? cachedBitmap))
        {
            if (cachedBitmap.LastWriteTime == lastWriteTime)
            {
                return cachedBitmap.Bitmap;
            }
        }

        if (_failedPaths.TryGetValue(path, out DateTime failedAt)
            && failedAt == lastWriteTime)
        {
            return cachedBitmap?.Bitmap;
        }

        try
        {
            Bitmap bitmap = new Bitmap(path);
            if (cachedBitmap != null)
            {
                cachedBitmap.Bitmap.Dispose();
            }

            _bitmaps[path] = new CachedBitmap(lastWriteTime, bitmap);
            _failedPaths.Remove(path);
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _failedPaths[path] = lastWriteTime;
            Logger.Warning<BoxArtPathToBitmapConverter>($"Could not load game artwork from '{path}'.");
            Logger.LogExceptionDetails<BoxArtPathToBitmapConverter>(ex);
            return cachedBitmap?.Bitmap;
        }
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();

    private sealed record CachedBitmap(DateTime LastWriteTime, Bitmap Bitmap);
}