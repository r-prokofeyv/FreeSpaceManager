using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>Chart color schemes and marks (FR-VIZ-05, UX-06).</summary>
[TestClass]
public sealed class ChartSchemeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeActions _fake = new();

    private async Task<ResultsViewModel> CreateAsync()
    {
        var r = new ResultsViewModel(Trees.Result(Trees.Sample()), new DisplayContext(new FakeStrings()), null, _fake.Services);
        await Task.WhenAll(r.ChartLoad, r.ContentLoad);
        return r;
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public async Task ByBranch_IsTheDefault_WithoutColorKeys()
    {
        var r = await CreateAsync();

        Assert.AreEqual(ChartScheme.Branch, r.Chart.Scheme);
        Assert.IsTrue(r.Chart.IsBranchScheme);
        Assert.IsFalse(r.Chart.IsTypeScheme);
        Assert.IsFalse(r.Chart.IsAgeScheme);
        Assert.IsFalse(r.Chart.Layout.HasColorKeys);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public async Task ByType_RebuildsWithKeys_ThenAgeAndBranchOnlyRedraw()
    {
        var r = await CreateAsync();
        var focus = r.Chart.Layout.Focus;
        var changed = new List<string?>();
        r.Chart.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await r.Chart.SetSchemeCommand.ExecuteAsync("Type");

        Assert.AreEqual(ChartScheme.Type, r.Chart.Scheme);
        Assert.IsTrue(r.Chart.IsTypeScheme);
        Assert.IsTrue(r.Chart.Layout.HasColorKeys);
        Assert.AreEqual(focus, r.Chart.Layout.Focus);
        CollectionAssert.Contains(changed, nameof(ChartViewModel.Scheme));
        CollectionAssert.Contains(changed, nameof(ChartViewModel.IsTypeScheme));

        var keyed = r.Chart.Layout;
        await r.Chart.SetSchemeCommand.ExecuteAsync("Age");
        await r.Chart.SetSchemeCommand.ExecuteAsync("Branch");

        Assert.AreSame(keyed, r.Chart.Layout); // the keys serve every scheme: no rebuild
        Assert.AreEqual(ChartScheme.Branch, r.Chart.Scheme);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public async Task FocusChange_KeepsTheKeysWhileTheSchemeNeedsThem()
    {
        var r = await CreateAsync();
        await r.Chart.SetSchemeCommand.ExecuteAsync("Age");

        r.NavigateTo(Trees.Find(r.Tree, "big"));
        await r.ChartLoad;

        Assert.IsTrue(r.Chart.Layout.HasColorKeys);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("Rainbow")]
    [DataRow("7")]
    [DataRow("Branch")]
    public async Task UnknownOrSameScheme_ChangesNothing(string? scheme)
    {
        var r = await CreateAsync();
        var layout = r.Chart.Layout;

        await r.Chart.SetSchemeCommand.ExecuteAsync(scheme);

        Assert.AreEqual(ChartScheme.Branch, r.Chart.Scheme);
        Assert.AreSame(layout, r.Chart.Layout);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public async Task AgeKeys_UseTheChartClock()
    {
        var tree = new FileTree(@"C:\z");
        var old = tree.AddChild(tree.Root, "old.pdf", new NodeData(100, 100, FileAttributeBits.Normal, 0, Now.AddDays(-400).UtcDateTime.ToFileTimeUtc(), UInt128.Zero, NodeTraits.None));
        tree.Complete(false);
        var chart = new ChartViewModel(tree, new DisplayContext(new FakeStrings()), SizeMode.Allocated, categories: FileCategoryClassifier.Default)
        {
            Clock = new FixedClock(Now),
        };
        await chart.LoadAsync(tree.Root);

        await chart.SetSchemeCommand.ExecuteAsync("Age");

        var segment = chart.Layout[chart.Layout.IndexOf(old)];
        Assert.AreEqual(3, segment.AgeStep); // 1–2 years
        Assert.AreEqual(FileCategory.Documents, segment.Category);
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-06")]
    public void Marks_CloudAndUnaccounted()
    {
        static SunburstSegment Segment(SegmentKind kind, NodeTraits traits) =>
            new(NodeId.None, NodeId.None, 1, 0, 10, 1, kind, 0, 1, traits, "s");

        Assert.AreEqual(NodeVisuals.InfoGlyph, ChartViewModel.Mark(Segment(SegmentKind.Unaccounted, NodeTraits.Virtual)));
        Assert.AreEqual(NodeVisuals.CloudGlyph, ChartViewModel.Mark(Segment(SegmentKind.File, NodeTraits.Cloud)));
        Assert.AreEqual(NodeVisuals.CloudGlyph, ChartViewModel.Mark(Segment(SegmentKind.Folder, NodeTraits.Directory | NodeTraits.CloudNotLoaded)));
        Assert.IsNull(ChartViewModel.Mark(Segment(SegmentKind.Folder, NodeTraits.Directory | NodeTraits.Cloud))); // downloaded OneDrive folder
        Assert.IsNull(ChartViewModel.Mark(Segment(SegmentKind.File, NodeTraits.None)));
        Assert.IsNull(ChartViewModel.Mark(Segment(SegmentKind.SmallItems, NodeTraits.None)));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
