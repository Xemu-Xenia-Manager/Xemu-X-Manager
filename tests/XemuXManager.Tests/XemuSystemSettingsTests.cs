using XemuXManager.Services;

namespace XemuXManager.Tests;

public sealed class XemuSystemSettingsTests
{
    [Test]
    public async Task BigScreenStartupPreferencePersistsBetweenInstances()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"xemu-system-settings-{Guid.NewGuid():N}");
        string settingsPath = Path.Combine(directory, "system-settings.json");

        try
        {
            XemuSystemSettings settings = new XemuSystemSettings(settingsPath);
            Assert.That(settings.StartBigScreenOnStartup, Is.False);

            await settings.SetStartBigScreenOnStartupAsync(true);

            XemuSystemSettings reloaded = new XemuSystemSettings(settingsPath);
            Assert.That(reloaded.StartBigScreenOnStartup, Is.True);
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