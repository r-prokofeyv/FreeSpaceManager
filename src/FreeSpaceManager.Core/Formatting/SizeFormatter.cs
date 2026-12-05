using System.Globalization;

namespace FreeSpaceManager.Core.Formatting;

/// <summary>Size units (UX-10, FR-SET-01): binary as in File Explorer (default) or decimal SI.</summary>
public enum SizeUnits
{
    Binary = 0,
    SI = 1,
}

/// <summary>
/// Size formatting (UX-10): 3 significant digits, UI culture, localized suffixes (from .resw).
/// Switches to the next unit from 1000 of the current one, so the number never exceeds 3 digits ("0.98 MB", not "1000 KB").
/// </summary>
public sealed class SizeFormatter
{
    private readonly string[] _suffixes;
    private readonly double _base;
    private readonly CultureInfo _culture;

    /// <param name="suffixes">Suffixes B, KB, MB, GB, TB, PB (≥ 2 elements).</param>
    public SizeFormatter(IReadOnlyList<string> suffixes, CultureInfo culture, SizeUnits units = SizeUnits.Binary)
    {
        ArgumentNullException.ThrowIfNull(suffixes);
        ArgumentNullException.ThrowIfNull(culture);
        if (suffixes.Count < 2)
        {
            throw new ArgumentException("At least two suffixes are required.", nameof(suffixes));
        }

        _suffixes = [.. suffixes];
        _culture = culture;
        _base = units == SizeUnits.Binary ? 1024d : 1000d;
        Units = units;
    }

    public SizeUnits Units { get; }

    public string Format(long bytes)
    {
        if (bytes < 0)
        {
            return "-" + Format(bytes == long.MinValue ? long.MaxValue : -bytes);
        }

        if (bytes < 1000)
        {
            return bytes.ToString("N0", _culture) + " " + _suffixes[0];
        }

        double value = bytes;
        int unit = 0;
        while (unit < _suffixes.Length - 1 && value >= 1000)
        {
            value /= _base;
            unit++;
        }

        string format = SignificantFormat(value);

        // 999.6 with "F0" rounds to 1000 — switch to the next unit.
        if (Math.Round(value, Decimals(format), MidpointRounding.AwayFromZero) >= 1000 && unit < _suffixes.Length - 1)
        {
            value /= _base;
            unit++;
            format = SignificantFormat(value);
        }

        return value.ToString(format, _culture) + " " + _suffixes[unit];
    }

    private static string SignificantFormat(double value)
    {
        if (value >= 100)
        {
            return "F0";
        }

        return value >= 10 ? "F1" : "F2";
    }

    private static int Decimals(string format) => format[1] - '0';
}
