using FreeSpaceManager.Core.Charts;

using Microsoft.UI.Xaml;

using Windows.UI.ViewManagement;

namespace FreeSpaceManager.App.Controls;

/// <summary>
/// The chart palette of the current theme or High Contrast colors (FR-VIZ-05, UX-06), for the chart and for the share bars
/// of the lists (UX-07).
/// </summary>
internal static class ChartPalettes
{
    private static readonly AccessibilitySettings Accessibility = new();

    public static ChartPalette Current(ElementTheme theme, UISettings settings)
    {
        if (!Accessibility.HighContrast)
        {
            return ChartPalette.For(theme == ElementTheme.Dark);
        }

        uint System(UIElementType type)
        {
            var c = settings.UIElementColor(type);
            return ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
        }

        return ChartPalette.HighContrast(
            System(UIElementType.Window), System(UIElementType.WindowText), System(UIElementType.GrayText), System(UIElementType.Highlight));
    }
}
