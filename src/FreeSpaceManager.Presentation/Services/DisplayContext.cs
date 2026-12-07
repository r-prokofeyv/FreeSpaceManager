using System.Globalization;

using FreeSpaceManager.Core.Formatting;

namespace FreeSpaceManager.Presentation.Services;

/// <summary>Formatting tools shared by list rows (UX-10): UI culture, units, strings.</summary>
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

    /// <summary>
    /// "size · N files · date" of a node (UX-02 status bar, FR-VIZ-03 tooltip; no percentages): <paramref name="fileCount"/> &lt; 0 —
    /// no count (a file); an unknown date is left out.
    /// </summary>
    public string Details(long size, long fileCount, long lastWrite)
    {
        var parts = new List<string>(3) { Size(size) };
        if (fileCount >= 0)
        {
            parts.Add(Strings.Format("Focus_FilesFormat", Count(fileCount)));
        }

        string date = DisplayFormat.ShortDate(lastWrite, Culture);
        if (date.Length > 0)
        {
            parts.Add(date);
        }

        return string.Join(" · ", parts);
    }
}
