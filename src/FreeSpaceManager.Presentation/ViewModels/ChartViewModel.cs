using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// Sunburst of the focus (FR-VIZ-01, FR-VIZ-02, FR-VIZ-06): the layout is built in the background on every focus change,
/// cancelled by a newer one and applied only if the model version did not change (FR-MODEL-01, NFR-PERF-06). The chart is
/// always shown, so it is always built. Labels are formatted here; drawing — the App control (ARC-09).
/// </summary>
public sealed partial class ChartViewModel : ObservableObject
{
    private readonly DisplayContext _display;
    private readonly SizeMode _mode;
    private readonly TabBuild<SunburstLayout> _build;
    private FileTree _tree;
    private readonly Action<ChartHover?>? _hoverChanged;
    private NodeId _hoveredNode = NodeId.None; // the hovered list row's node (FR-VIZ-03), kept across layouts

    /// <param name="hoverChanged">Receives every new <see cref="Hover"/> (the "Under cursor" card, UX-02).</param>
    internal ChartViewModel(
        FileTree tree, DisplayContext display, SizeMode mode, Action<ChartHover?>? hoverChanged = null, SunburstOptions? options = null)
    {
        _tree = tree;
        _display = display;
        _mode = mode;
        _hoverChanged = hoverChanged;
        Options = (options ?? SunburstOptions.Default).Clamped();
        _build = new(
            () => _tree,
            (buildTree, focus) => cancellationToken => SunburstLayout.Build(buildTree, focus, _mode, Options, cancellationToken),
            layout => Layout = layout,
            () => Layout = SunburstLayout.Empty,
            loading => IsLoading = loading,
            active: true);
    }

    /// <summary>The current layout; <see cref="SunburstLayout.Empty"/> until the first one is built.</summary>
    [ObservableProperty]
    public partial SunburstLayout Layout { get; private set; } = SunburstLayout.Empty;

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    /// <summary>Layout settings, already in their allowed ranges.</summary>
    public SunburstOptions Options { get; }

    /// <summary>Accessible name of the chart (FR-VIZ-07).</summary>
    public string AutomationName => _display.Strings.GetString("Chart_AutomationName");

    public Task LoadAsync(NodeId focus) => _build.LoadAsync(focus);

    /// <summary>Label of a segment (FR-VIZ-06): the name; "System / unaccounted"; "N small items".</summary>
    public string Label(in SunburstSegment segment) => segment.Kind switch
    {
        SegmentKind.SmallItems => _display.Strings.Format("Chart_SmallItemsFormat", _display.Count(segment.ItemCount)),
        SegmentKind.Unaccounted => _display.Strings.GetString("Node_Unaccounted"),
        _ => segment.Name ?? string.Empty,
    };

    /// <summary>Size text of a segment (UX-10).</summary>
    public string SizeText(in SunburstSegment segment) => _display.Size(segment.Size);

    /// <summary>
    /// Highlighted segment index in <see cref="Layout"/> (FR-VIZ-03): under the chart pointer or of the hovered list row;
    /// <see cref="SunburstHitTest.Center"/> — the center; <see cref="SunburstHitTest.None"/> — nothing.
    /// </summary>
    [ObservableProperty]
    public partial int HoveredIndex { get; private set; } = SunburstHitTest.None;

    /// <summary>What is under the chart pointer (tooltip, "Under cursor" card); <see langword="null"/> — the pointer is not over the chart.</summary>
    [ObservableProperty]
    public partial ChartHover? Hover { get; private set; }

    /// <summary>
    /// The chart pointer is over segment <paramref name="index"/> (a <see cref="SunburstHitTest"/> result). Ignored while
    /// there is no layout or it is older than the tree (first build, rebuild after a deletion): it would describe nothing
    /// or nodes that changed.
    /// </summary>
    public void HoverAt(int index)
    {
        if (!IsCurrent || (index != SunburstHitTest.Center && (index < 0 || index >= Layout.Count)))
        {
            index = SunburstHitTest.None;
        }

        _hoveredNode = NodeId.None;
        if (index == HoveredIndex && (Hover is not null || index == SunburstHitTest.None))
        {
            return; // the pointer moved inside the same segment: nothing to redraw (NFR-PERF-05)
        }

        HoveredIndex = index;
        Hover = index == SunburstHitTest.None ? null : Describe(index);
    }

    /// <summary>
    /// A list row is hovered: its segment, its "N small items" or its nearest drawn ancestor is highlighted. The node is kept,
    /// so the highlight is found again on the next layout while the pointer stays on the row.
    /// </summary>
    public void HoverNode(NodeId node)
    {
        _hoveredNode = node;
        Hover = null;
        HoveredIndex = Locate(Layout);
    }

    /// <summary>The pointer left the chart or the list.</summary>
    public void ClearHover()
    {
        _hoveredNode = NodeId.None;
        Hover = null;
        HoveredIndex = SunburstHitTest.None;
    }

    /// <summary>The layout is built and matches the tree (FR-MODEL-01).</summary>
    private bool IsCurrent => !Layout.Focus.IsNone && Layout.ModelVersion == _tree.ModelVersion;

    private int Locate(SunburstLayout layout) =>
        _hoveredNode.IsNone ? SunburstHitTest.None : SunburstHighlight.Locate(layout, _tree, _hoveredNode);

    /// <summary>Pointer over a list row ("Contents", tree, "Large files") or off the list (<see langword="null"/>).</summary>
    [RelayCommand]
    private void HoverRow(object? row) => HoverNode(row switch
    {
        ContentRowViewModel content => content.Id,
        TreeRowViewModel folder => folder.Id,
        LargeFileRowViewModel file => file.Id,
        _ => NodeId.None,
    });

    partial void OnHoverChanged(ChartHover? value) => _hoverChanged?.Invoke(value);

    // A new layout has other indices: the pointer highlight is dropped (the next move finds it again); a hovered row's node
    // is looked up in the new layout, because the row does not report the pointer again while it stays on it.
    partial void OnLayoutChanged(SunburstLayout value)
    {
        Hover = null;
        HoveredIndex = Locate(value);
    }

    /// <summary>Only for a current layout (<see cref="HoverAt"/>).</summary>
    private ChartHover Describe(int index)
    {
        var layout = Layout;
        if (index == SunburstHitTest.Center)
        {
            return DescribeCenter(layout);
        }

        ref readonly var segment = ref layout[index];
        if (segment.Kind == SegmentKind.SmallItems || !_tree.IsValid(segment.Node))
        {
            return new ChartHover(Label(segment), _display.Details(segment.Size, -1, 0), NodeVisuals.FileGlyph);
        }

        return DescribeNode(Label(segment), segment.Size, _tree.GetInfo(segment.Node));
    }

    /// <summary>The center: the focus itself.</summary>
    private ChartHover DescribeCenter(SunburstLayout layout)
    {
        var focus = layout.Focus;
        var info = _tree.GetInfo(focus);
        return DescribeNode(NodeVisuals.Title(_tree, focus, info.Flags, _display.Strings), layout.FocusSize, info);
    }

    /// <summary>"size · N files · date" (FR-VIZ-03; no percentages — owner, 2026-12-06), the size as drawn on the chart.</summary>
    private ChartHover DescribeNode(string title, long size, in NodeInfo info) =>
        new(title, _display.Details(size, info.IsDirectory ? info.FileCount : -1, info.LastWrite), NodeVisuals.Glyph(info.Flags));

    /// <summary>Completes when no background build reads the tree (ARC-04, single writer).</summary>
    internal Task IdleAsync() => _build.IdleAsync();

    internal void Detach()
    {
        _build.Detach();
        ClearHover();
        Layout = SunburstLayout.Empty;
        _tree = ResultsViewModel.DetachedTree;
    }
}
