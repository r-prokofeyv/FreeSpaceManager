using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>"Contents" row (FR-LIST-01, UX-07): icon, name, size; files, modified date, %; share bar.</summary>
public sealed class ContentRowViewModel : CommunityToolkit.Mvvm.ComponentModel.ObservableObject, IDetailsRow
{
    private readonly DisplayContext _display;
    private readonly long _focusSize;

    internal ContentRowViewModel(FileTree tree, NodeId id, long focusSize, DisplayContext display, SizeModeSelector size)
    {
        _display = display;
        _focusSize = focusSize;
        Id = id;
        var info = tree.GetInfo(id);
        Flags = info.Flags;
        Name = NodeVisuals.Name(tree, id, info.Flags, display.Strings);
        Size = size(info);
        FileCount = info.IsDirectory ? info.FileCount : -1;
        LastWrite = info.LastWrite;
        Glyph = NodeVisuals.Glyph(info.Flags);
        Hint = NodeVisuals.Hint(info.Flags, display.Strings);
    }

    public NodeId Id { get; }

    /// <summary>Position in the current list (selection order for actions is the list order).</summary>
    public int Index { get; internal set; }

    public NodeTraits Flags { get; }

    public bool IsDirectory => Flags.HasFlag(NodeTraits.Directory);

    public string Name { get; }

    public string Glyph { get; }

    public string Hint { get; }

    public string ToolTip => Hint.Length == 0 ? Name : Name + Environment.NewLine + Hint;

    public long Size { get; }

    /// <summary>Files in the folder; −1 for a file.</summary>
    public int FileCount { get; }

    public long LastWrite { get; }

    /// <summary>Share of the focus for the bar, 0…1.</summary>
    public double Fraction => DisplayFormat.Fraction(Size, _focusSize);

    public string SizeText => field ??= _display.Size(Size);

    public string PercentText => field ??= DisplayFormat.Percent(Size, _focusSize, _display.Culture);

    public string FilesText => field ??= FileCount < 0 ? string.Empty : _display.Strings.Format("Focus_FilesFormat", _display.Count(FileCount));

    public string ModifiedText => field ??= DisplayFormat.ShortDate(LastWrite, _display.Culture);

    /// <summary>Second line of the row (UX-07): "N files · date"; a file has the date alone.</summary>
    public string DetailText => field ??= string.Join(" · ", new[] { FilesText, ModifiedText }.Where(part => part.Length > 0));

    public string TileText => string.Empty;

    public string DetailTail => string.Empty;

    public string RightText => PercentText;

    public string ChevronGlyph => string.Empty;

    /// <summary>The tile takes the color of the node's chart segment (UX-07).</summary>
    public uint? TileColor => null;

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01): "name, size, %".</summary>
    public override string ToString() => Name + ", " + SizeText + ", " + PercentText;
}
