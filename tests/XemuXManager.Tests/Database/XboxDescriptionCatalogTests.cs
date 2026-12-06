using XemuXManager.Database;

namespace XemuXManager.Tests.Database;

public sealed class XboxGameCatalogTests
{
    [Test]
    public async Task EmbeddedCatalogContainsAuthoredEntriesAndMatchesTitles()
    {
        XboxGameCatalog catalog = await XboxGameCatalogDatabase.LoadAsync();

        Assert.That(catalog.Count, Is.EqualTo(1170));
        IReadOnlyList<XemuXManager.Database.Models.Xbox.XboxGameCatalogEntry> matches =
            catalog.Search("Agent Under Fire");
        Assert.That(matches, Is.Not.Empty);
        Assert.That(matches[0].Name, Is.EqualTo("James Bond 007: Agent Under Fire"));
    }

    [Test]
    public async Task SearchFindsTermsFromGameSummary()
    {
        XboxGameCatalog catalog = await XboxGameCatalogDatabase.LoadAsync();

        IReadOnlyList<XemuXManager.Database.Models.Xbox.XboxGameCatalogEntry> matches =
            catalog.Search("GameCube PlayStation 2");

        Assert.That(matches.Any(match => match.Name == "James Bond 007: Agent Under Fire"), Is.True);
    }

    [Test]
    public async Task FindMatchUsesExactCatalogNameWhenIdentifiersAreUnavailable()
    {
        XboxGameCatalog catalog = await XboxGameCatalogDatabase.LoadAsync();

        XemuXManager.Database.Models.Xbox.XboxGameCatalogEntry? match =
            catalog.FindMatch(null, null, "James Bond 007: Agent Under Fire");

        Assert.That(match?.Name, Is.EqualTo("James Bond 007: Agent Under Fire"));
    }

    [Test]
    public async Task SaveUpdatedEntryPersistsIdentifiersAndLibraryNameAlias()
    {
        XboxGameCatalog catalog = await XboxGameCatalog.LoadEmbeddedAsync();
        XemuXManager.Database.Models.Xbox.XboxGameCatalogEntry selected =
            catalog.Search("Agent Under Fire")[0];
        string titleId = string.IsNullOrWhiteSpace(selected.TitleId) ? "0x12345678" : selected.TitleId;
        string tag = string.IsNullOrWhiteSpace(selected.Tag) ? "EA/013" : selected.Tag;
        XemuXManager.Database.Models.Xbox.XboxGameCatalogEntry saved =
            XboxGameCatalog.CreateSavedEntry(selected, titleId, tag, "007 - Agent Under Fire");
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "xboxd_final.json");

        try
        {
            await catalog.SaveUpdatedEntryAsync(path, selected, saved);
            XboxGameCatalog reloaded = await XboxGameCatalog.LoadFromFileAsync(path);
            Assert.That(reloaded.Count, Is.EqualTo(1170));
            XemuXManager.Database.Models.Xbox.XboxGameCatalogEntry? match =
                reloaded.FindMatch(titleId, tag.Replace('/', '_'), "007 - Agent Under Fire");

            Assert.That(match?.Name, Is.EqualTo("James Bond 007: Agent Under Fire"));
            Assert.That(match?.Summary, Is.EqualTo(selected.Summary));
            Assert.That(match?.Aliases, Does.Contain("007 - Agent Under Fire"));
            Assert.That(
                reloaded.Search("007 - Agent Under Fire").Any(
                    entry => entry.Name == "James Bond 007: Agent Under Fire"),
                Is.True);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }

    [Test]
    public async Task UserCatalogFileStoresOnlySavedRecordsWithFullMetadata()
    {
        XboxGameCatalog catalog = await XboxGameCatalog.LoadEmbeddedAsync();
        XemuXManager.Database.Models.Xbox.XboxGameCatalogEntry selected =
            catalog.Search("Agent Under Fire")[0];
        string titleId = string.IsNullOrWhiteSpace(selected.TitleId) ? "0x12345678" : selected.TitleId;
        string tag = string.IsNullOrWhiteSpace(selected.Tag) ? "EA/013" : selected.Tag;
        XemuXManager.Database.Models.Xbox.XboxGameCatalogEntry saved =
            XboxGameCatalog.CreateSavedEntry(selected, titleId, tag, "007 - Agent Under Fire");
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "xboxd_user_entries.json");

        try
        {
            await XboxGameCatalog.SaveUserEntryAsync(path, saved);
            IReadOnlyList<XemuXManager.Database.Models.Xbox.XboxGameCatalogEntry> entries =
                await XboxGameCatalog.LoadSavedEntriesAsync(path);

            Assert.That(entries, Has.Count.EqualTo(1));
            Assert.That(entries[0].Summary, Is.EqualTo(selected.Summary));
            Assert.That(entries[0].Genres, Is.EqualTo(selected.Genres));
            Assert.That(entries[0].Aliases, Does.Contain("007 - Agent Under Fire"));

            catalog.MergeSavedEntries(entries);
            Assert.That(
                catalog.FindMatch(titleId, tag.Replace('/', '_'), "007 - Agent Under Fire")?.Name,
                Is.EqualTo("James Bond 007: Agent Under Fire"));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }

    [Test]
    public async Task EmptySearchReturnsNoMatches()
    {
        XboxGameCatalog catalog = await XboxGameCatalogDatabase.LoadAsync();

        Assert.That(catalog.Search(" "), Is.Empty);
    }
}