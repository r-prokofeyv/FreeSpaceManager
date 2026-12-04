using System.Globalization;

namespace FreeSpaceManager.Core.Formatting;

/// <summary>Единицы размеров (UX-10, FR-SET-01): двоичные как в Проводнике (по умолчанию) или десятичные SI.</summary>
public enum SizeUnits
{
    Binary = 0,
    SI = 1,
}

/// <summary>
/// Форматирование размеров (UX-10): 3 значащие цифры, культура UI, локализованные суффиксы (из .resw).
/// Переход к следующей единице — с 1000 текущих, чтобы число не превышало 3 цифр («0,98 МБ», а не «1000 КБ»).
/// </summary>
public sealed class SizeFormatter
{
    private readonly string[] _suffixes;
    private readonly double _base;
    private readonly CultureInfo _culture;

    /// <param name="suffixes">Суффиксы Б, КБ, МБ, ГБ, ТБ, ПБ (≥ 2 элементов).</param>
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

        // 999,6 при «F0» округляется до 1000 — переходим к следующей единице.
        if (Math.Round(value, Decimals(format), MidpointRounding.AwayFromZero) >= 1000 && unit < _suffixes.Length - 1)
        {
            value /= _base;
            unit++;
            format = SignificantFormat(value);
        }

        return value.ToString(format, _culture) + " " + _suffixes[unit];
    }

    private static string SignificantFormat(double value) => value >= 100 ? "F0" : value >= 10 ? "F1" : "F2";

    private static int Decimals(string format) => format[1] - '0';
}
