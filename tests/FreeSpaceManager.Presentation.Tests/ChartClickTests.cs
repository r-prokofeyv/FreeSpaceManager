using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

using static FreeSpaceManager.Presentation.Tests.ResultsTestHelpers;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>Clicks on the sunburst (FR-VIZ-04, FR-VIZ-02, UX-06).</summary>
[TestClass]
public sealed class ChartClickTests
{
    private readonly FakeActions _fake = new();

    private async Task<ResultsViewModel> CreateAsync()
    {
        var r = new ResultsViewModel(Trees.Result(Tree()), new DisplayContext(new FakeStrings()), null, _fake.Services);
        await Task.WhenAll(r.ChartLoad, r.ContentLoad);
        return r;
    }

    /// <summary>
    /// Root: "data" (folder "deep" with a large file and five small ones, a huge file), "file.bin" and five small files
    /// (an "N small items" in ring 1). "deep"'s small files are an "N small items" in ring 3.
    /// </summary>
    private static FileTree Tree()
    {
        var tree = new FileTree(@"D:\Click", NodeData.Directory());
        var data = tree.AddChild(tree.Root, "data", NodeData.Directory());
        tree.AddChild(data, "huge.bin", NodeData.File(100_000, 100_000));
        var deep = tree.AddChild(data, "deep", NodeData.Directory());
        tree.AddChild(deep, "d.bin", NodeData.File(50_000, 50_000));
        for (int i = 0; i < 5; i++)
        {
            tree.AddChild(deep, $"s{i}", NodeData.File(10, 10));
            tree.AddChild(tree.Root, $"r{i}", NodeData.File(10, 10));
        }

        tree.AddChild(tree.Root, "file.bin", NodeData.File(40_000, 40_000));
        tree.Complete(attributeHardLinks: false);
        return tree;
    }

    /// <summary>The "N small items" segment of <paramref name="parent"/> in the current layout.</summary>
    private static int SmallItemsOf(ResultsViewModel r, string parent)
    {
        var id = parent.Length == 0 ? r.Tree.Root : Trees.Find(r.Tree, parent);
        var segments = r.Chart.Layout.Segments;
        for (int i = 0; i < segments.Length; i++)
        {
            if (segments[i].Kind == SegmentKind.SmallItems && segments[i].Parent == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// The background build finished before the test looked (rare, a loaded thread pool): there was no moment between
    /// "started" and "applied" to check.
    /// </summary>
    private static void SkipIfBuilt(bool built)
    {
        if (built)
        {
            Assert.Inconclusive("the background build finished before the check");
        }
    }

    private static string[] Names(ResultsViewModel r) => [.. r.Content.Items.Select(row => row.Name)];

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public async Task FolderClick_MakesItTheFocusEverywhere()
    {
        var r = await CreateAsync();
        var data = Trees.Find(r.Tree, "data");

        Assert.IsTrue(r.Chart.ClickAt(IndexOf(r, "data")));
        await Task.WhenAll(r.ChartLoad, r.ContentLoad);

        Assert.AreEqual(data, r.Focus);
        Assert.AreEqual(data, r.Chart.Layout.Focus);
        Assert.AreEqual(data, r.Content.Focus);
        Assert.AreEqual(data, r.Breadcrumbs[^1].Id);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public async Task CenterClick_GoesUp_NothingAtTheRoot()
    {
        var r = await CreateAsync();
        r.NavigateTo(Trees.Find(r.Tree, @"data\deep"));
        await r.ChartLoad;

        r.Chart.ClickAt(SunburstHitTest.Center);
        await r.ChartLoad;
        Assert.AreEqual(Trees.Find(r.Tree, "data"), r.Focus);

        r.Chart.ClickAt(SunburstHitTest.Center);
        await r.ChartLoad;
        r.Chart.ClickAt(SunburstHitTest.Center);
        Assert.AreEqual(r.Tree.Root, r.Focus);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public async Task ClickOutsideTheSegments_DoesNothing()
    {
        var r = await CreateAsync();

        Assert.IsFalse(r.Chart.ClickAt(SunburstHitTest.None));
        Assert.IsFalse(r.Chart.ClickAt(r.Chart.Layout.Count));
        Assert.AreEqual(r.Tree.Root, r.Focus);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public async Task ClickWhileTheNewFocusLayoutIsBuilding_IsIgnored()
    {
        var r = await CreateAsync();
        int file = IndexOf(r, "file.bin");

        Assert.IsTrue(r.Chart.ClickAt(IndexOf(r, "data"))); // the new layout is built in the background
        bool ignored = !r.Chart.ClickAt(file) && !r.Chart.ClickAt(SunburstHitTest.Center);
        SkipIfBuilt(r.Chart.Layout.Focus != r.Tree.Root);

        Assert.IsTrue(ignored, "a click on the previous picture");
        Assert.IsTrue(r.Chart.SelectedNode.IsNone);
        Assert.AreEqual(Trees.Find(r.Tree, "data"), r.Focus);

        await r.ChartLoad;

        Assert.AreEqual(Trees.Find(r.Tree, "data"), r.Chart.Layout.Focus);
        Assert.IsTrue(r.Chart.ClickAt(IndexOf(r, @"data\huge.bin")));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public async Task FileClick_SelectsItInTheChartPane()
    {
        var r = await CreateAsync();
        var file = Trees.Find(r.Tree, "file.bin");
        int index = IndexOf(r, "file.bin");

        Assert.IsTrue(r.Chart.ClickAt(index));

        Assert.AreEqual(ActivePane.Chart, r.ActivePane);
        Assert.AreEqual(file, r.Chart.SelectedNode);
        Assert.AreEqual(index, r.Chart.SelectedIndex);
        Assert.IsTrue(r.Actions.Selection.SequenceEqual([file]));
        Assert.AreEqual("file.bin", r.Actions.Title);
        Assert.AreEqual(r.Tree.Root, r.Focus);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public async Task ChartSelection_IsDroppedByAnotherPaneOrAFocusChange()
    {
        var r = await CreateAsync();
        r.Chart.ClickAt(IndexOf(r, "file.bin"));

        r.ActivatePane(ActivePane.Content);

        Assert.IsTrue(r.Chart.SelectedNode.IsNone);
        Assert.AreEqual(-1, r.Chart.SelectedIndex);
        Assert.IsTrue(r.Actions.Selection.SequenceEqual([r.Tree.Root]));

        r.Chart.ClickAt(IndexOf(r, "file.bin"));
        r.NavigateTo(Trees.Find(r.Tree, "data"));

        Assert.IsTrue(r.Chart.SelectedNode.IsNone);
        Assert.IsTrue(r.Actions.Selection.SequenceEqual([Trees.Find(r.Tree, "data")]));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-02")]
    public async Task SmallItemsClick_FiltersContents_ChipClearsIt()
    {
        var r = await CreateAsync();
        r.SelectedTab = DetailsTab.LargeFiles;

        Assert.IsTrue(r.Chart.ClickAt(SmallItemsOf(r, string.Empty)));
        await r.ContentLoad;

        Assert.AreEqual(DetailsTab.Content, r.SelectedTab);
        Assert.AreEqual(r.Tree.Root, r.Focus);
        Assert.IsTrue(r.Content.IsSmallItemsFilter);
        Assert.AreEqual("Chart_SmallItemsFormat(5)", r.Content.FilterText);
        Assert.AreSequenceEqual(["r0", "r1", "r2", "r3", "r4"], Names(r).Order().ToArray());

        await r.Content.ClearFilterAsync();

        Assert.IsFalse(r.Content.IsSmallItemsFilter);
        Assert.AreEqual(string.Empty, r.Content.FilterText);
        Assert.HasCount(7, r.Content.Items);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-02")]
    public async Task SmallItemsChip_AppearsWithTheFilteredList()
    {
        var r = await CreateAsync();

        r.Chart.ClickAt(SmallItemsOf(r, string.Empty)); // the filtered list is built in the background
        bool chipEarly = r.Content.IsSmallItemsFilter;
        SkipIfBuilt(r.Content.Items.Count != 7);

        Assert.IsFalse(chipEarly, "no empty chip while the list is built");

        await r.ContentLoad;

        Assert.IsTrue(r.Content.IsSmallItemsFilter);
        Assert.AreEqual("Chart_SmallItemsFormat(5)", r.Content.FilterText);
        Assert.HasCount(5, r.Content.Items);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-02")]
    public async Task DeepSmallItemsClick_FocusesTheirFolderFirst()
    {
        var r = await CreateAsync();
        int aggregate = SmallItemsOf(r, @"data\deep");
        Assert.AreEqual(3, r.Chart.Layout[aggregate].Ring);

        r.Chart.ClickAt(aggregate);
        await Task.WhenAll(r.ChartLoad, r.ContentLoad);

        Assert.AreEqual(Trees.Find(r.Tree, @"data\deep"), r.Focus);
        Assert.IsTrue(r.Content.IsSmallItemsFilter);
        Assert.AreSequenceEqual(["s0", "s1", "s2", "s3", "s4"], Names(r).Order().ToArray());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-02")]
    public async Task SmallItemsFilter_IsDroppedOnFocusChange()
    {
        var r = await CreateAsync();
        r.Chart.ClickAt(SmallItemsOf(r, string.Empty));
        await r.ContentLoad;

        r.NavigateTo(Trees.Find(r.Tree, "data"));
        await r.ContentLoad;

        Assert.IsFalse(r.Content.IsSmallItemsFilter);
        Assert.AreSequenceEqual(["huge.bin", "deep"], Names(r));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-02")]
    public async Task FolderWithoutSmallItems_ShowsTheWholeListWithoutAChip()
    {
        var r = await CreateAsync();
        r.NavigateTo(Trees.Find(r.Tree, "data"));
        await r.ContentLoad;

        await r.Content.ShowSmallItemsAsync();

        Assert.IsFalse(r.Content.IsSmallItemsFilter);
        Assert.AreEqual(string.Empty, r.Content.FilterText);
        Assert.HasCount(2, r.Content.Items);
    }
}
