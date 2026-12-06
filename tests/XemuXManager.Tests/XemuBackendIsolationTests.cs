using System.Text.Json;
using NUnit.Framework;
using XemuXManager.Xemu;

namespace XemuXManager.Tests;

public class XemuBackendIsolationTests
{
    [Test]
    public async Task MigrateLegacyAppData_CopiesMissingFilesAndPreservesCurrentFiles()
    {
        string root = Path.Combine(Path.GetTempPath(), "XemuXManager.Tests", Guid.NewGuid().ToString("N"));
        string legacyRoot = Path.Combine(root, "legacy");
        string currentRoot = Path.Combine(root, "current");
        string legacyConfig = Path.Combine(legacyRoot, "xemu", "xemu.toml");
        string currentConfig = Path.Combine(currentRoot, "xemu", "xemu.toml");

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(legacyConfig)!);
            Directory.CreateDirectory(Path.GetDirectoryName(currentConfig)!);
            await File.WriteAllTextAsync(legacyConfig, "legacy config");
            await File.WriteAllTextAsync(currentConfig, "current config");
            await File.WriteAllTextAsync(Path.Combine(legacyRoot, "playtime.json"), "legacy playtime");

            XemuAppDataPaths.MigrateLegacyData(legacyRoot, currentRoot);

            Assert.That(await File.ReadAllTextAsync(currentConfig), Is.EqualTo("current config"));
            Assert.That(await File.ReadAllTextAsync(Path.Combine(currentRoot, "playtime.json")),
                Is.EqualTo("legacy playtime"));
            Assert.That(File.Exists(legacyConfig), Is.True);
            Assert.That(File.Exists(Path.Combine(currentRoot, ".legacy-app-data-migrated")), Is.True);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [Test]
    public async Task GlobalConfigUsesTheConfiguredStandaloneInstallDirectory()
    {
        string root = Path.Combine(Path.GetTempPath(), "XemuXManager.Tests", Guid.NewGuid().ToString("N"));
        string installDirectory = Path.Combine(root, "xemu");
        string playtimeFile = Path.Combine(root, "playtime.json");

        try
        {
            XemuBackend backend = new XemuBackend(installDirectory, playtimeFile);
            await backend.WriteGlobalConfigAsync(new Dictionary<string, object>
            {
                ["general.show_welcome"] = true
            });

            Dictionary<string, object>? config = await backend.ReadGlobalConfigAsync();

            Assert.That(config, Is.Not.Null);
            Assert.That(config!["general.show_welcome"], Is.EqualTo(true));
            Assert.That(File.Exists(Path.Combine(installDirectory, "xemu.toml")), Is.True);
            Assert.That(File.Exists(Path.Combine(root, "xemu.toml")), Is.False);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [Test]
    public void ReadExcludedGamePathsNormalizesAndDeduplicatesValidPaths()
    {
        string gamePath = Path.Combine(Path.GetTempPath(), "XemuXManager.Tests", "game.iso");
        string serialized = JsonSerializer.Serialize(new
        {
            ExcludedGamePaths = new object?[]
            {
                gamePath, Path.Combine(Path.GetTempPath(), "XemuXManager.Tests", ".", "game.iso"), null, " "
            }
        });
        using JsonDocument document = JsonDocument.Parse(serialized);

        HashSet<string> paths = XemuLibraryState.ReadExcludedGamePaths(document.RootElement);

        Assert.That(paths, Has.Count.EqualTo(1));
        Assert.That(paths.Single(), Is.EqualTo(Path.GetFullPath(gamePath)));
    }

    [TestCase("disc.iso")]
    [TestCase("disc.ISO")]
    [TestCase("disc.xiso")]
    [TestCase("disc.XISO")]
    public void SupportedGameImagesAcceptIsoAndXiso(string path) => Assert.That(XemuLibraryState.IsSupportedGameImage(path), Is.True);

    [TestCase("disc.zip")]
    [TestCase("disc.iso.txt")]
    public void SupportedGameImagesRejectOtherExtensions(string path) => Assert.That(XemuLibraryState.IsSupportedGameImage(path), Is.False);

    [Test]
    public void GetRecentlyPlayedReturnsNewestGamesFirstAndOmitsNeverPlayedGames()
    {
        DateTime now = DateTime.UtcNow;
        List<GameEntry> games = new List<GameEntry>
        {
            new GameEntry
            {
                Name = "Older",
                LastPlayed = now.AddDays(-2)
            },
            new GameEntry
            {
                Name = "Never played"
            },
            new GameEntry
            {
                Name = "Newest",
                LastPlayed = now
            },
            new GameEntry
            {
                Name = "Middle",
                LastPlayed = now.AddDays(-1)
            }
        };

        IReadOnlyList<GameEntry> recent = XemuLibraryState.GetRecentlyPlayed(games, 2);

        Assert.That(recent.Select(game => game.Name), Is.EqualTo(new[]
        {
            "Newest", "Middle"
        }));
    }

    [Test]
    public void GetRecentlyPlayedRejectsNonPositiveLimit() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => XemuLibraryState.GetRecentlyPlayed(Array.Empty<GameEntry>(), 0));

    [Test]
    public void PlaytimeChangesNotifyTheDisplayProperty()
    {
        GameEntry game = new GameEntry();
        List<string?> changedProperties = new List<string?>();
        game.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        game.LastPlayed = DateTime.UtcNow;
        game.TimePlayed = TimeSpan.FromMinutes(5);

        Assert.That(changedProperties, Does.Contain(nameof(GameEntry.PlaytimeDisplay)));
    }

    [Test]
    public async Task LibraryScanCacheRefreshesWhenNestedGameFilesChange()
    {
        string root = Path.Combine(Path.GetTempPath(), "XemuXManager.Tests", Guid.NewGuid().ToString("N"));
        string nestedFolder = Path.Combine(root, "nested");
        Directory.CreateDirectory(nestedFolder);
        await File.WriteAllTextAsync(Path.Combine(nestedFolder, "first.iso"), string.Empty);
        XemuBackend backend = new XemuBackend(
            Path.Combine(root, "xemu"),
            Path.Combine(root, "playtime.json"));

        try
        {
            List<GameEntry> firstScan = await backend.ScanLibraryAsync(root);
            firstScan[0].Name = "Changed only in this result";

            List<GameEntry> cachedScan = await backend.ScanLibraryAsync(root);
            Assert.That(cachedScan, Has.Count.EqualTo(1));
            Assert.That(cachedScan[0].Name, Is.EqualTo("first"));
            Assert.That(cachedScan[0], Is.Not.SameAs(firstScan[0]));

            await File.WriteAllTextAsync(Path.Combine(nestedFolder, "second.XISO"), string.Empty);
            List<GameEntry> updatedScan = cachedScan;
            for (int attempt = 0; attempt < 40 && updatedScan.Count < 2; attempt++)
            {
                await Task.Delay(50);
                updatedScan = await backend.ScanLibraryAsync(root);
            }

            Assert.That(updatedScan.Select(game => game.Name), Is.EquivalentTo(new[]
            {
                "first", "second"
            }));
        }
        finally
        {
            backend.Dispose();
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }
}