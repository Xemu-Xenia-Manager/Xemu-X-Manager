using System.Globalization;
using System.IO;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using XemuXManager.Logging;

namespace XemuXManager.Converters;

public sealed class BoxArtPathToBitmapConverter : IValueConverter
{
    private readonly Dictionary<string, Bitmap> _bitmaps = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _failedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        if (_bitmaps.TryGetValue(path, out Bitmap? bitmap))
        {
            return bitmap;
        }

        if (!_failedPaths.Add(path))
        {
            return null;
        }

        try
        {
            bitmap = new Bitmap(path);
            _bitmaps.Add(path, bitmap);
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Logger.Warning<BoxArtPathToBitmapConverter>($"Could not load game artwork from '{path}'.");
            Logger.LogExceptionDetails<BoxArtPathToBitmapConverter>(ex);
            return null;
        }
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}