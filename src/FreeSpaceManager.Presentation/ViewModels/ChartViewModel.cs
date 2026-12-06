using CommunityToolkit.Mvvm.ComponentModel;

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

    internal ChartViewModel(FileTree tree, DisplayContext display, SizeMode mode, SunburstOptions? options = null)
    {
        _tree = tree;
        _display = display;
        _mode = mode;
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

    /// <summary>Completes when no background build reads the tree (ARC-04, single writer).</summary>
    internal Task IdleAsync() => _build.IdleAsync();

    internal void Detach()
    {
        _build.Detach();
        Layout = SunburstLayout.Empty;
        _tree = ResultsViewModel.DetachedTree;
    }
}
