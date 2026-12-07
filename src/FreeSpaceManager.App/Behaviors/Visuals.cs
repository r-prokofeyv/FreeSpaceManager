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
            brush = new(Color(argb));
            Brushes[argb] = brush;
        }

        return brush;
    }

    /// <summary>For an element that takes no room without a text or glyph.</summary>
    public static Microsoft.UI.Xaml.Visibility ShownWhenAny(string text) =>
        string.IsNullOrEmpty(text) ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;

    /// <summary>For the element shown instead of another one while <paramref name="condition"/> is false.</summary>
    public static Microsoft.UI.Xaml.Visibility HiddenWhen(bool condition) =>
        condition ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;

    /// <summary>Color from 0xAARRGGBB (category and chart colors, ARC-10, ARC-09).</summary>
    public static global::Windows.UI.Color Color(uint argb) =>
        global::Windows.UI.Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
}
