using Microsoft.UI.Xaml.Media;

namespace FreeSpaceManager.App.Behaviors;

/// <summary>Helpers for <c>x:Bind</c> functions.</summary>
public static class Visuals
{
    /// <summary>Brush from 0xAARRGGBB (category color, ARC-10).</summary>
    public static SolidColorBrush Brush(uint argb) =>
        new(global::Windows.UI.Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
}
