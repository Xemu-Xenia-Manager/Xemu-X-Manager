using System.Net.Http;
using XemuXManager.Logging;
using XemuXManager.Xemu;

namespace XemuXManager.Services;

public sealed class XemuArtworkService
{
    private static readonly HttpClient HttpClient = new HttpClient
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    public static async Task<string?> GetBackCoverPathAsync(GameEntry game, string coversDirectory)
    {
        if (string.IsNullOrWhiteSpace(game.Tag))
        {
            return null;
        }

        string safeTag = Path.GetFileName(game.Tag.Replace('/', '_').Replace('\\', '_'));
        string localPath = Path.Combine(coversDirectory, $"{safeTag}_back.jpg");
        if (File.Exists(localPath))
        {
            return localPath;
        }

        try
        {
            Directory.CreateDirectory(coversDirectory);
            string encodedTag = string.Join("/", game.Tag.Split('/').Select(Uri.EscapeDataString));
            string url = $"https://raw.githubusercontent.com/xemu-project/xdb/master/titles/{encodedTag}/cover_back.jpg";
            byte[] imageBytes = await HttpClient.GetByteArrayAsync(url);
            if (imageBytes.Length <= 100)
            {
                throw new InvalidDataException("The back-cover image response was empty or incomplete.");
            }

            await File.WriteAllBytesAsync(localPath, imageBytes);
            return localPath;
        }
        catch (Exception ex) when (ex is HttpRequestException
                                       or IOException
                                       or UnauthorizedAccessException
                                       or TaskCanceledException)
        {
            Logger.Warning<XemuArtworkService>($"Could not load back-cover artwork for '{game.Name}'.");
            Logger.LogExceptionDetails<XemuArtworkService>(ex);
            return null;
        }
    }
}