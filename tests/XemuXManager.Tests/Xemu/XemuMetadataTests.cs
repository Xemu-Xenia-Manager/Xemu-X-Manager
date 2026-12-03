using XemuXManager.Xemu;

namespace XemuXManager.Tests.Xemu;

[TestFixture]
public class XemuMetadataTests
{
    [TestCase("titleid:55530043")]
    [TestCase("tag:US/067")]
    public async Task Lookup_IdentifierInput_ReturnsCanonicalGameName(string input)
    {
        string tempDirectory = Path.Combine(Path.GetTempPath(), $"xemu-metadata-{Guid.NewGuid():N}");
        string coversDirectory = Path.Combine(tempDirectory, "covers");
        Directory.CreateDirectory(tempDirectory);
        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(tempDirectory, "compat_list.json"),
                """[{"name":"America's Army - Rise of the Soldier","title_id":"55530043","status":"Playable"}]""");

            XemuMetadata metadata = new XemuMetadata();
            metadata.Initialize(coversDirectory);
            await metadata.LoadAsync();

            (string? name, _, _) = metadata.Lookup(input)!.Value;
            (string? rating, string? resolvedTitleId) = metadata.GetCompatibilityByTitleId("55530043");

            Assert.That(name, Is.EqualTo("America's Army - Rise of the Soldier"));
            Assert.That(rating, Is.EqualTo("Playable"));
            Assert.That(resolvedTitleId, Is.EqualTo("55530043"));
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestCase("MS/081")]
    [TestCase("MS_081")]
    [TestCase("4d530051")]
    [TestCase("Conker: Live & Reloaded")]
    public async Task Lookup_ResolvesTagTitleIdAndArtworkPath(string input)
    {
        string tempDirectory = Path.Combine(Path.GetTempPath(), $"xemu-metadata-{Guid.NewGuid():N}");
        string coversDirectory = Path.Combine(tempDirectory, "covers");
        Directory.CreateDirectory(tempDirectory);
        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(tempDirectory, "compat_list.json"),
                """[{"title":"Conker: Live & Reloaded","status":"Playable","image":"https://raw.githubusercontent.com/xemu-project/xdb/master/titles/MS/081/cover_front_thumbnail.jpg"}]""");

            XemuMetadata metadata = new XemuMetadata();
            metadata.Initialize(coversDirectory);
            await metadata.LoadAsync();

            (string? name, string? rating, string? titleId)? result = metadata.Lookup(input);
            Assert.That(result?.name, Is.EqualTo("Conker: Live & Reloaded"));
            Assert.That(result?.rating, Is.EqualTo("Playable"));
            Assert.That(result?.titleId, Is.EqualTo("4d530051"));
            Assert.That(metadata.GetTagFromTitleId(result!.Value.titleId!), Is.EqualTo("MS/081"));

            string artworkPath = Path.Combine(coversDirectory, "4d530051.jpg");
            string staleTagArtworkPath = Path.Combine(coversDirectory, "MS_081.jpg");
            await File.WriteAllBytesAsync(artworkPath, [1]);
            await File.WriteAllBytesAsync(staleTagArtworkPath, [2]);
            Assert.That(metadata.GetBoxArtPath("MS/081"), Is.EqualTo(artworkPath));
            Assert.That(metadata.GetBoxArtPath("4d530051"), Is.EqualTo(artworkPath));
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }
}