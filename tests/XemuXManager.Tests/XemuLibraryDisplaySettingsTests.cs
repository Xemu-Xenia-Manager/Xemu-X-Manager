using XemuXManager.Services;

namespace XemuXManager.Tests;

public class XemuLibraryDisplaySettingsTests
{
    [Test]
    public void ZoomChangesNotifyListenersOnlyWhenTheValueChanges()
    {
        XemuLibraryDisplaySettings settings = new XemuLibraryDisplaySettings();
        int notifications = 0;
        settings.ZoomLevelChanged += (_, _) => notifications++;

        settings.SetZoomLevel(1.5);
        settings.SetZoomLevel(1.5);

        Assert.That(notifications, Is.EqualTo(1));
    }
}
