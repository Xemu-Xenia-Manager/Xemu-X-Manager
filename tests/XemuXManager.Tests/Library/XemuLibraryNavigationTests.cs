using XemuXManager.Views.Pages;
using XemuXManager.Xemu;

namespace XemuXManager.Tests.Library;

public sealed class XemuLibraryNavigationTests
{
    [TestCase(4, 1, 5, 0)]
    [TestCase(0, -1, 5, 4)]
    [TestCase(2, 12, 5, 4)]
    public void WrapIndexCyclesAcrossCollectionBounds(int current, int offset, int count, int expected) =>
        Assert.That(XemuLibraryView.WrapIndex(current, offset, count), Is.EqualTo(expected));

    [Test]
    public void WrapIndexRejectsAnEmptyCollection() => Assert.Throws<ArgumentOutOfRangeException>(() => XemuLibraryView.WrapIndex(0, 1, 0));

    [TestCase(0, 300, 285, 285, 1000, 270)]
    [TestCase(300, 300, 285, 285, 1000, 285)]
    [TestCase(0, 300, 100, 100, 1000, 0)]
    public void ScrollOffsetKeepsSelectedCardFullyVisible(
        double currentOffset,
        double viewportSize,
        double itemStart,
        double itemSize,
        double extentSize,
        double expected)
    {
        Assert.That(
            XemuLibraryView.GetScrollOffsetForItem(
                currentOffset,
                viewportSize,
                itemStart,
                itemSize,
                extentSize),
            Is.EqualTo(expected));
    }

    [Test]
    public void SelectedGameUsesBackCoverAndUnselectedGameUsesFrontCover()
    {
        GameEntry game = new GameEntry
        {
            BoxArtPath = "front.jpg",
            BackCoverPath = "back.jpg"
        };

        Assert.That(game.DisplayCoverPath, Is.EqualTo("front.jpg"));

        game.IsSelected = true;
        Assert.That(game.DisplayCoverPath, Is.EqualTo("back.jpg"));

        game.IsSelected = false;
        Assert.That(game.DisplayCoverPath, Is.EqualTo("front.jpg"));
    }

    [Test]
    public void SelectedGameFallsBackToFrontCoverOrPlaceholder()
    {
        GameEntry game = new GameEntry
        {
            BoxArtPath = "front.jpg",
            IsSelected = true
        };

        Assert.That(game.DisplayCoverPath, Is.EqualTo("front.jpg"));
        Assert.That(game.HasDisplayCover, Is.True);

        game.BoxArtPath = null;

        Assert.That(game.DisplayCoverPath, Is.Null);
        Assert.That(game.HasDisplayCover, Is.False);
    }
}