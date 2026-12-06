using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using XemuXManager;
using XemuXManager.Converters;

namespace XemuXManager.Tests.Converters;

public sealed class BoxArtPathToBitmapConverterTests
{
    [OneTimeSetUp]
    public void InitializeAvalonia()
        => AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();

    [Test]
    public void MissingArtworkUsesXboxLogoPlaceholder()
    {
        BoxArtPathToBitmapConverter converter = new BoxArtPathToBitmapConverter();

        object? result = converter.Convert(
            null,
            typeof(Bitmap),
            null,
            CultureInfo.InvariantCulture);

        Assert.That(result, Is.TypeOf<Bitmap>());
    }

    [Test]
    public void UpdatedArtworkFileReloadsTheCachedBitmap()
    {
        string path = Path.Combine(Path.GetTempPath(), $"xbox-art-{Guid.NewGuid():N}.png");
        try
        {
            using (Stream source = AssetLoader.Open(new Uri(
                       "avares://XemuXManager/Assets/Xbox-Logo-2001-2005-300x300.png")))
            using (FileStream destination = File.Create(path))
            {
                source.CopyTo(destination);
            }

            BoxArtPathToBitmapConverter converter = new BoxArtPathToBitmapConverter();
            Bitmap first = (Bitmap)converter.Convert(
                path,
                typeof(Bitmap),
                null,
                CultureInfo.InvariantCulture)!;
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(2));

            Bitmap refreshed = (Bitmap)converter.Convert(
                path,
                typeof(Bitmap),
                null,
                CultureInfo.InvariantCulture)!;

            Assert.That(refreshed, Is.Not.SameAs(first));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
