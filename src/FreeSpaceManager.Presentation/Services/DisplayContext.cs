using System.Globalization;

using FreeSpaceManager.Core.Formatting;

namespace FreeSpaceManager.Presentation.Services;

/// <summary>Общие для строк списков средства форматирования (04 §7): культура UI, единицы, строки.</summary>
public sealed class DisplayContext
{
    public DisplayContext(IStringProvider strings, SizeUnits units = SizeUnits.Binary)
    {
        ArgumentNullException.ThrowIfNull(strings);
        Strings = strings;
        Sizes = new SizeFormatter(strings.GetString("Size_Suffixes").Split(';'), strings.Culture, units);
    }

    public IStringProvider Strings { get; }

    public CultureInfo Culture => Strings.Culture;

    public SizeFormatter Sizes { get; }

    public string Size(long bytes) => Sizes.Format(bytes);

    public string Count(long value) => value.ToString("N0", Culture);
}
