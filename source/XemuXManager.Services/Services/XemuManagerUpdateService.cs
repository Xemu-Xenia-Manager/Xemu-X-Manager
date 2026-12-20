using System.Text.Json;
using System.Text.RegularExpressions;

namespace XemuXManager.Services;

public sealed class XemuManagerUpdateService
{
    private const string LatestReleaseApiUrl =
        "https://api.github.com/repos/Xemu-Xenia-Manager/Xemu-X-Manager/releases/latest";

    public const string LatestReleaseUrl =
        "https://github.com/Xemu-Xenia-Manager/Xemu-X-Manager/releases/latest";

    public async Task<(string LatestVersion, bool IsUpdateAvailable)> CheckForUpdateAsync(
        Version currentVersion,
        CancellationToken cancellationToken = default)
    {
        using HttpClient client = new HttpClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("XemuXManager");
        using HttpResponseMessage response = await client.GetAsync(
            LatestReleaseApiUrl,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using JsonDocument document = await JsonDocument.ParseAsync(
            stream,
            cancellationToken: cancellationToken);
        string tag = document.RootElement.GetProperty("tag_name").GetString()
                     ?? throw new JsonException("The latest release does not contain a tag name.");
        Version latestVersion = ParseReleaseVersion(tag);
        return (latestVersion.ToString(3), latestVersion > currentVersion);
    }

    private static Version ParseReleaseVersion(string tag)
    {
        Match match = Regex.Match(tag, @"\d+(?:\.\d+){0,2}");
        if (!match.Success)
        {
            throw new JsonException($"The release tag '{tag}' does not contain a version.");
        }

        string normalized = match.Value;
        int componentCount = normalized.Count(character => character == '.') + 1;
        while (componentCount < 3)
        {
            normalized += ".0";
            componentCount++;
        }

        return Version.Parse(normalized);
    }
}