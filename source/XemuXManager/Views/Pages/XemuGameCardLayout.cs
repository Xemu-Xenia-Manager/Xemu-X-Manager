using Avalonia;
using Avalonia.Controls;

namespace XemuXManager.Views.Pages;

internal static class XemuGameCardLayout
{
    internal const double BaseWidth = 178;
    internal const double BaseHeight = 270;
    internal const double BaseMargin = 6;
    private const double DashboardListPadding = 20;

    internal static void Apply(Border card, double zoom)
    {
        card.Width = BaseWidth * zoom;
        card.Height = BaseHeight * zoom;
        card.Margin = new Thickness(BaseMargin * zoom);
    }

    internal static double GetBigScreenListHeight(double zoom)
        => (BaseHeight + 2 * BaseMargin) * zoom + DashboardListPadding;
}