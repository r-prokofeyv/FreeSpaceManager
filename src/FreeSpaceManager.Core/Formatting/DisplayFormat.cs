using System.Globalization;

namespace FreeSpaceManager.Core.Formatting;

/// <summary>Форматирование процентов, дат и длинных путей (04 §7).</summary>
public static class DisplayFormat
{
    /// <summary>Строка «нет значения» для процентов при нулевом фокусе.</summary>
    public const string Dash = "—";

    /// <summary>Доля <paramref name="part"/> от <paramref name="whole"/>: 1 знак; &lt; 0,1% → «&lt; 0,1%»; при нулевом целом — «—».</summary>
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

    /// <summary>Доля для полос (0…1); при нулевом целом — 0.</summary>
    public static double Fraction(long part, long whole) =>
        whole <= 0 || part <= 0 ? 0 : Math.Min(1d, (double)part / whole);

    /// <summary>Дата изменения из FILETIME (короткий формат культуры) или пустая строка, если даты нет.</summary>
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

    /// <summary>Обрезка в середине: «C:\Users\…\file.txt» длиной не больше <paramref name="maxChars"/> (04 §7).</summary>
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

    /// <summary>Длительность «м:сс» или «ч:мм:сс».</summary>
    public static string Elapsed(TimeSpan elapsed, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (elapsed < TimeSpan.Zero)
        {
            elapsed = TimeSpan.Zero;
        }

        return elapsed.TotalHours >= 1
            ? string.Format(culture, @"{0}:{1:mm\:ss}", (int)elapsed.TotalHours, elapsed)
            : string.Format(culture, "{0}:{1:ss}", (int)elapsed.TotalMinutes, elapsed);
    }
}
