using System.Globalization;

namespace FreeSpaceManager.Core.Formatting;

/// <summary>Formatting of percentages, dates and long paths (UX-10).</summary>
public static class DisplayFormat
{
    /// <summary>"No value" string for percentages when the focus is zero.</summary>
    public const string Dash = "—";

    /// <summary>Share of <paramref name="part"/> in <paramref name="whole"/>: 1 decimal; &lt; 0.1% → "&lt; 0.1%"; when the whole is zero — "—".</summary>
    public static string Percent(long part, long whole, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (whole <= 0)
        {
            return Dash;
        }

        double percent = part * 100d / whole;
        if (part > 0 && percent < 0.1)
        {
            return "< " + 0.1.ToString("0.0", culture) + "%";
        }

        return percent.ToString("0.0", culture) + "%";
    }

    /// <summary>Share for bars (0…1); when the whole is zero — 0.</summary>
    public static double Fraction(long part, long whole) =>
        whole <= 0 || part <= 0 ? 0 : Math.Min(1d, (double)part / whole);

    /// <summary>Modification date from FILETIME (culture short format), or an empty string if there is no date.</summary>
    public static string ShortDate(long fileTime, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (fileTime <= 0)
        {
            return string.Empty;
        }

        try
        {
            return DateTime.FromFileTime(fileTime).ToString("d", culture);
        }
        catch (ArgumentOutOfRangeException)
        {
            return string.Empty;
        }
    }

    /// <summary>Middle truncation: "C:\Users\…\file.txt" no longer than <paramref name="maxChars"/> (UX-10).</summary>
    public static string MiddleEllipsis(string text, int maxChars)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxChars, 3);
        if (text.Length <= maxChars)
        {
            return text;
        }

        int keep = maxChars - 1;
        int head = (keep + 1) / 2;
        int tail = keep - head;
        return string.Concat(text.AsSpan(0, head), "…", text.AsSpan(text.Length - tail));
    }

    /// <summary>Duration "m:ss" or "h:mm:ss".</summary>
    public static string Elapsed(TimeSpan duration, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (duration < TimeSpan.Zero)
        {
            duration = TimeSpan.Zero;
        }

        return duration.TotalHours >= 1
            ? string.Format(culture, @"{0}:{1:mm\:ss}", (int)duration.TotalHours, duration)
            : string.Format(culture, "{0}:{1:ss}", (int)duration.TotalMinutes, duration);
    }
}
