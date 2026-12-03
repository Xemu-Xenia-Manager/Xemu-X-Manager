using XemuXManager.Database;

namespace XemuXManager.Tests.Database;

public sealed class XboxDescriptionCatalogTests
{
    [Test]
    public async Task EmbeddedCatalogContainsDescriptionData()
    {
        XboxDescriptionCatalog catalog = await XboxDescriptionDatabase.LoadAsync();

        Assert.That(catalog.Count, Is.GreaterThanOrEqualTo(1170));
        Assert.That(catalog.FindById(12844)?.Name, Is.EqualTo("RoboCop"));
    }

    [Test]
    public async Task EmbeddedCatalogFindsDescriptionByXboxTitleId()
    {
        XboxDescriptionCatalog catalog = await XboxDescriptionDatabase.LoadAsync();

        IReadOnlyList<XemuXManager.Database.Models.Xbox.XboxDescription> matches =
            catalog.FindByTitleId("0x4D4A0009");

        Assert.That(matches, Has.Count.EqualTo(1));
        Assert.That(matches[0].Name, Is.EqualTo("Advent Rising"));
    }

    [Test]
    public async Task ExactNameLookupKeepsAmbiguousMatches()
    {
        XboxDescriptionCatalog catalog = await XboxDescriptionDatabase.LoadAsync();

        IReadOnlyList<XemuXManager.Database.Models.Xbox.XboxDescription> matches =
            catalog.FindExactNameMatches("Doom 3: Resurrection of Evil");

        Assert.That(matches, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task SearchReturnsDescriptionCandidates()
    {
        XboxDescriptionCatalog catalog = await XboxDescriptionDatabase.LoadAsync();

        IReadOnlyList<XemuXManager.Database.Models.Xbox.XboxDescription> matches = catalog.Search("RoboCop");

        Assert.That(matches, Is.Not.Empty);
        Assert.That(matches[0].Name, Is.EqualTo("RoboCop"));
    }

    [Test]
    public async Task MatchStorePersistsTitleIdAndNameAssociations()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string filePath = Path.Combine(directory, "matches.json");

        try
        {
            XboxDescriptionMatchStore store = new XboxDescriptionMatchStore(filePath);
            await store.SaveAsync("0x1234ABCD", "Example Game", 12844);
            await store.SaveAsync(null, "Another Game", 351395);

            XboxDescriptionMatchStore reloaded = new XboxDescriptionMatchStore(filePath);

            Assert.That(await reloaded.FindAsync("1234abcd", "Different Name"), Is.EqualTo(12844));
            Assert.That(await reloaded.FindAsync("0xFFFFFFFF", "Example Game"), Is.Null);
            Assert.That(await reloaded.FindAsync(null, " another-game "), Is.EqualTo(351395));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }
}