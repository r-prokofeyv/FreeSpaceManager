using Microsoft.UI.Xaml.Media;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>Helpers for <c>x:Bind</c> functions.</summary>
public static class Visuals
{
    // Only a handful of category colors exist; one brush per color instead of one per bound row. UI thread only.
    private static readonly Dictionary<uint, SolidColorBrush> Brushes = [];

    /// <summary>Brush from 0xAARRGGBB (category color, ARC-10).</summary>
    public static SolidColorBrush Brush(uint argb)
    {
        if (!Brushes.TryGetValue(argb, out var brush))
        {
            brush = new(global::Windows.UI.Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
            Brushes[argb] = brush;
        }

        return brush;
    }
}
