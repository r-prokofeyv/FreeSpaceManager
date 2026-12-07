using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>
/// Sunburst of the focus (FR-VIZ-01, FR-VIZ-02, FR-VIZ-06): the layout is built in the background on every focus change,
/// cancelled by a newer one and applied only if the model version did not change (FR-MODEL-01, NFR-PERF-06). The chart is
/// always shown, so it is always built. Labels and marks are formatted here; drawing — the App control (ARC-09).
/// Color scheme (FR-VIZ-05): "by type" and "by age" need the color keys of the layout — switching to them rebuilds it if
/// the latest build was started without keys; otherwise only the picture is redrawn. Not saved until the settings page (I6.1).
/// </summary>
public sealed partial class ChartViewModel : ObservableObject
{
    private readonly DisplayContext _display;
    private readonly SizeMode _mode;
    private readonly TabBuild<SunburstLayout> _build;
    private FileTree _tree;
    private readonly Action<ChartHover?>? _hoverChanged;
    private readonly IChartHost? _host;
    private readonly FileCategoryClassifier _categories;
    private NodeId _hoveredNode = NodeId.None; // the hovered list row's node (FR-VIZ-03), kept across layouts
    private bool _keysRequested; // the latest build, shown or still running, was started with the color keys
    private readonly HashSet<NodeId> _opening = []; // files whose "Open" has not returned yet

    /// <param name="hoverChanged">Receives every new <see cref="Hover"/> (the "Under cursor" card, UX-02).</param>
    /// <param name="host">Navigation, selection and "Contents" for clicks (FR-VIZ-04).</param>
    /// <param name="categories">File categories of the "by type" scheme (FR-LIST-03).</param>
    internal ChartViewModel(
        FileTree tree,
        DisplayContext display,
        SizeMode mode,
        Action<ChartHover?>? hoverChanged = null,
        SunburstOptions? options = null,
        IChartHost? host = null,
        FileCategoryClassifier? categories = null)
    {
        _tree = tree;
        _display = display;
        _mode = mode;
        _hoverChanged = hoverChanged;
        _host = host;
        _categories = categories ?? FileCategoryClassifier.Default;
        Options = (options ?? SunburstOptions.Default).Clamped();
        _build = new(
            () => _tree,
            StartBuild,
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

    /// <summary>"Now" of the "by age" scheme (tests set their own).</summary>
    internal TimeProvider Clock { private get; init; } = TimeProvider.System;

    /// <summary>Color scheme (FR-VIZ-05); "by branch" by default.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBranchScheme), nameof(IsTypeScheme), nameof(IsAgeScheme))]
    public partial ChartScheme Scheme { get; private set; }

    public bool IsBranchScheme => Scheme == ChartScheme.Branch;

    public bool IsTypeScheme => Scheme == ChartScheme.Type;

    public bool IsAgeScheme => Scheme == ChartScheme.Age;

    /// <summary>The scheme menu (UX-02 command bar): <paramref name="scheme"/> is a <see cref="ChartScheme"/> name.</summary>
    [RelayCommand]
    private Task SetSchemeAsync(string? scheme)
    {
        if (!Enum.TryParse<ChartScheme>(scheme, ignoreCase: false, out var value) || !Enum.IsDefined(value) || value == Scheme)
        {
            return Task.CompletedTask;
        }

        Scheme = value;
        return value != ChartScheme.Branch && !_keysRequested ? _build.ReloadAsync() : Task.CompletedTask;
    }

    /// <summary>On the UI thread: captures the scheme and "now"; the layout (and its color keys if needed) is built in the background.</summary>
    private Func<CancellationToken, SunburstLayout> StartBuild(FileTree tree, NodeId focus)
    {
        bool keys = Scheme != ChartScheme.Branch;
        _keysRequested = keys;
        long now = Clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var options = Options;
        return cancellationToken => SunburstLayout.Build(
            tree, focus, _mode, options, keys ? new SunburstColoring(_categories.MapExtensions(tree), now) : null, cancellationToken);
    }

    /// <summary>
    /// The mark drawn before a segment's label (UX-06, Segoe Fluent Icons as in the lists): cloud — a cloud file or a
    /// not-downloaded folder (<see cref="NodeVisuals.Glyph"/>), info — unaccounted space; <see langword="null"/> — none.
    /// </summary>
    public static string? Mark(in SunburstSegment segment) => segment.Kind switch
    {
        SegmentKind.Unaccounted => NodeVisuals.InfoGlyph,
        SegmentKind.File or SegmentKind.Folder when NodeVisuals.Glyph(segment.Traits) == NodeVisuals.CloudGlyph => NodeVisuals.CloudGlyph,
        _ => null,
    };

    /// <summary>
    /// The object selected on the chart (UX-06): a file by a click; a file or a folder by a right click or keys, a folder
    /// without becoming the focus (owner, 2026-12-07); <see cref="NodeId.None"/> — nothing (the focus is the target).
    /// </summary>
    [ObservableProperty]
    public partial NodeId SelectedNode { get; private set; } = NodeId.None;

    /// <summary>Index of <see cref="SelectedNode"/>'s segment in <see cref="Layout"/>, or -1 (drawn with an outline).</summary>
    [ObservableProperty]
    public partial int SelectedIndex { get; private set; } = -1;

    /// <summary>
    /// A click on segment <paramref name="index"/> (a <see cref="SunburstHitTest"/> result; FR-VIZ-04, FR-VIZ-02): a folder
    /// becomes the focus, the center goes one level up, a file is selected, "N small items" are listed in "Contents".
    /// Ignored while the layout of a new focus is still being built (the click would hit the previous picture) and on a
    /// layout older than the tree; the control ignores clicks during a transition. Returns whether the click did something.
    /// </summary>
    public bool ClickAt(int index)
    {
        if (!AcceptsInput)
        {
            return false;
        }

        if (index == SunburstHitTest.Center)
        {
            _host.GoUp();
            return true;
        }

        return index >= 0 && index < Layout.Count && Click(_host, Layout[index]);
    }

    /// <summary>
    /// Clicks and keys act on what is shown: a current layout of the focus being built — not the previous picture while the
    /// new one is built (FR-MODEL-01).
    /// </summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNullWhen(true, nameof(_host))]
    private bool AcceptsInput => _host is not null && IsCurrent && Layout.Focus == _build.Focus;

    /// <summary>
    /// A right click on segment <paramref name="index"/> (FR-VIZ-08): a folder or a file is selected without changing the
    /// focus, the center selects the focus. Returns whether the object menu applies (not to "N small items", unaccounted
    /// space or outside the segments).
    /// </summary>
    public bool SelectAt(int index)
    {
        if (!AcceptsInput)
        {
            return false;
        }

        if (index == SunburstHitTest.Center)
        {
            Select(SunburstHitTest.Center, _host);
            return true;
        }

        if (index < 0 || index >= Layout.Count || !SunburstNavigation.IsSelectable(Layout[index]))
        {
            return false;
        }

        Select(index, _host);
        return true;
    }

    /// <summary>
    /// An arrow key (UX-09): the selection moves along the ring, to the parent or to the first child; with nothing selected
    /// ←, → or ↓ selects ring 1's first segment. Narrator announces the new selection (FR-VIZ-07). A move drops the pointer
    /// hover, so the card names what the actions now apply to, not what the resting pointer is over. Returns whether it moved.
    /// </summary>
    public bool Move(ChartMove direction)
    {
        if (!AcceptsInput)
        {
            return false;
        }

        int current = SelectedIndex;
        if (current < 0 && direction == ChartMove.Parent)
        {
            return false; // the focus is the target already: up a level is Backspace (UX-09)
        }

        int next = current < 0 ? SunburstNavigation.First(Layout) : Target(Layout, current, direction);
        if (next == SunburstHitTest.None || next == current)
        {
            return false;
        }

        ClearHover();
        Select(next, _host);
        string text = next == SunburstHitTest.Center
            ? Announcement(DescribeCenter(Layout).Title, Layout.FocusSize)
            : Announcement(Label(Layout[next]), Layout[next].Size);
        Announced?.Invoke(this, new ChartAnnouncementEventArgs(text));
        return true;
    }

    private static int Target(SunburstLayout layout, int current, ChartMove direction) => direction switch
    {
        ChartMove.Previous => SunburstNavigation.Adjacent(layout, current, -1),
        ChartMove.Next => SunburstNavigation.Adjacent(layout, current, 1),
        ChartMove.Parent => SunburstNavigation.Parent(layout, current),
        ChartMove.Child => SunburstNavigation.FirstChild(layout, current),
        _ => SunburstHitTest.None,
    };

    /// <summary>Narrator text for a keyboard selection (FR-VIZ-07): "name, size"; raised on the UI thread.</summary>
    public event EventHandler<ChartAnnouncementEventArgs>? Announced;

    private string Announcement(string name, long size) => _display.Strings.Format("Chart_AnnouncementFormat", name, _display.Size(size));

    private void Select(int index, IChartHost host)
    {
        SelectedNode = index >= 0 ? Layout[index].Node : NodeId.None;
        host.ChartSelectionChanged();
    }

    /// <summary>
    /// Enter (UX-09): the selected folder becomes the focus, the selected file is opened (ADR-018); nothing selected — nothing.
    /// A file still being opened does not block Enter on anything else; it is just not opened a second time meanwhile.
    /// </summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ActivateAsync()
    {
        if (!AcceptsInput || SelectedIndex < 0)
        {
            return Task.CompletedTask;
        }

        ref readonly var segment = ref Layout[SelectedIndex];
        if (segment.Kind == SegmentKind.Folder)
        {
            _host.NavigateTo(segment.Node);
            return Task.CompletedTask;
        }

        return segment.Kind == SegmentKind.File ? OpenOnceAsync(_host, segment.Node) : Task.CompletedTask;
    }

    /// <summary>Opens <paramref name="file"/> unless it is being opened already (a held Enter repeats).</summary>
    private async Task OpenOnceAsync(IChartHost host, NodeId file)
    {
        if (!_opening.Add(file))
        {
            return;
        }

        try
        {
            await host.OpenAsync(file);
        }
        finally
        {
            _opening.Remove(file);
        }
    }

    /// <summary>
    /// A double click on segment <paramref name="index"/> (UX-06): a file the first click selected is opened. A folder is not:
    /// its first click already zoomed into it (FR-VIZ-04), and a segment of the new picture under the pointer is not the one
    /// clicked. Returns whether the file is being opened.
    /// </summary>
    public bool DoubleClickAt(int index)
    {
        bool selectedFile = index >= 0 && index == SelectedIndex && Layout[index].Kind == SegmentKind.File;
        if (!AcceptsInput || !selectedFile)
        {
            return false;
        }

        ActivateCommand.Execute(parameter: null);
        return true;
    }

    /// <summary>The chart got keyboard focus (Tab, a click): its selection, or the focus, becomes the actions' target (UX-06).</summary>
    public void Focused()
    {
        if (_host is not null && !Layout.Focus.IsNone)
        {
            _host.ChartSelectionChanged();
        }
    }

    private bool Click(IChartHost host, in SunburstSegment segment)
    {
        switch (segment.Kind)
        {
            case SegmentKind.Folder:
                host.NavigateTo(segment.Node);
                return true;
            case SegmentKind.File:
                SelectedNode = segment.Node;
                host.ChartSelectionChanged();
                return true;
            case SegmentKind.SmallItems:
                host.ShowSmallItems(segment.Parent);
                return true;
            default:
                return false; // unaccounted space: nothing to act on
        }
    }

    /// <summary>
    /// Members of the ring-1 "N small items" of <paramref name="folder"/>'s own chart (FR-VIZ-02): the same size mode and
    /// options as the chart. Any thread; the caller keeps the tree unchanged (ARC-04).
    /// </summary>
    internal IReadOnlyList<NodeId> SmallItemsOf(NodeId folder) => SunburstLayout.SmallChildren(_tree, folder, _mode, Options);

    /// <summary>Another pane took the selection, or the focus changed.</summary>
    internal void ClearSelection() => SelectedNode = NodeId.None;

    partial void OnSelectedNodeChanged(NodeId value) => SelectedIndex = Layout.IndexOf(value);

    /// <summary>"N small items" (FR-VIZ-02): the chart's aggregate label and the "Contents" filter chip.</summary>
    internal static string SmallItemsText(DisplayContext display, long count) =>
        display.Strings.Format("Chart_SmallItemsFormat", display.Count(count));

    /// <summary>Label of a segment (FR-VIZ-06): the name; "System / unaccounted"; "N small items".</summary>
    public string Label(in SunburstSegment segment) => segment.Kind switch
    {
        SegmentKind.SmallItems => SmallItemsText(_display, segment.ItemCount),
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
        SelectedIndex = value.IndexOf(SelectedNode);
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
        ClearSelection();
        Layout = SunburstLayout.Empty;
        _tree = ResultsViewModel.DetachedTree;
    }
}
