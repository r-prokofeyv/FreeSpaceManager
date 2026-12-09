using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

using static FreeSpaceManager.Presentation.Tests.ResultsTestHelpers;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>Sunburst of the focus (FR-VIZ-01, FR-VIZ-02, FR-VIZ-06, FR-MODEL-01, FR-MODEL-02).</summary>
[TestClass]
public sealed class ChartTests
{
    private readonly FakeActions _fake = new();

    private async Task<ResultsViewModel> CreateAsync(FileTree? tree = null)
    {
        var r = new ResultsViewModel(Trees.Result(tree ?? Trees.Sample()), new DisplayContext(new FakeStrings()), null, _fake.Services);
        await Task.WhenAll(r.ChartLoad, r.ContentLoad);
        return r;
    }

    private static void AssertSelected(ResultsViewModel r, string path)
    {
        Assert.AreEqual("Status_Selected", r.StatusDetail.Label);
        Assert.AreEqual(path, r.StatusDetail.Name);
    }

    private static string[] Ring(ResultsViewModel r, int ring) => [.. r.Chart.Layout.Ring(ring).ToArray().Select(s => r.Chart.Label(s))];

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-01")]
    public async Task Created_LaysOutTheRoot()
    {
        var r = await CreateAsync();

        Assert.AreEqual(r.Tree.Root, r.Chart.Layout.Focus);
        Assert.AreSequenceEqual(["big", "z.txt", "small"], Ring(r, 1)); // "empty" (0 B) is not drawn
        Assert.AreSequenceEqual(["a.bin", "sub", "b.bin"], Ring(r, 2));
        Assert.AreSequenceEqual(["c.bin"], Ring(r, 3));
        Assert.IsFalse(r.Chart.IsLoading);
        Assert.AreEqual(SunburstOptions.Default, r.Chart.Options);
        Assert.AreEqual("Chart_AutomationName", r.Chart.AutomationName);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-01")]
    public async Task FocusChange_RebuildsTheLayout()
    {
        var r = await CreateAsync();
        var big = Trees.Find(r.Tree, "big");

        r.NavigateTo(big);
        await r.ChartLoad;

        Assert.AreEqual(big, r.Chart.Layout.Focus);
        Assert.AreSequenceEqual(["a.bin", "sub"], Ring(r, 1));
        Assert.AreEqual(700, r.Chart.Layout.FocusSize);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public async Task QuickFocusChanges_OnlyTheLastIsApplied()
    {
        var r = await CreateAsync();
        var big = Trees.Find(r.Tree, "big");
        var small = Trees.Find(r.Tree, "small");

        r.NavigateTo(big);
        var first = r.ChartLoad;
        r.NavigateTo(small);
        await Task.WhenAll(first, r.ChartLoad);

        Assert.AreEqual(small, r.Chart.Layout.Focus);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public async Task AfterDeletion_LayoutHasNoDeletedNodes()
    {
        var r = Select(await CreateAsync(), "z.txt");

        await r.Actions.DeleteAsync();
        await r.ChartLoad;

        Assert.AreSequenceEqual(["big", "small"], Ring(r, 1));
        Assert.AreEqual(r.Tree.ModelVersion, r.Chart.Layout.ModelVersion);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-02")]
    public async Task ZeroSizedFocus_CenterSaysEmpty_NoRings()
    {
        var r = await CreateAsync();

        r.NavigateTo(Trees.Find(r.Tree, "empty"));
        await r.ChartLoad;

        Assert.IsTrue(r.Chart.Layout.IsEmpty);
        Assert.AreEqual("Focus_Empty", r.FocusFilesText);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-02")]
    [TestProperty("Requirement", "FR-VIZ-06")]
    public async Task Labels_SmallItemsAndUnaccounted_AreLocalized()
    {
        var tree = new FileTree(@"C:\", NodeData.Directory());
        tree.AddChild(tree.Root, "big", NodeData.File(0, 100_000));
        for (int i = 0; i < 3; i++)
        {
            tree.AddChild(tree.Root, $"s{i}", NodeData.File(0, 10));
        }

        tree.Complete(attributeHardLinks: false);
        tree.SetUnaccounted(50_000);
        var r = await CreateAsync(tree);

        Assert.AreSequenceEqual(["big", "Node_Unaccounted", "Chart_SmallItemsFormat(3)"], Ring(r, 1));
        Assert.AreEqual("30 B", r.Chart.SizeText(r.Chart.Layout.Ring(1)[2]));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-03")]
    public async Task PointerOverSegment_TooltipAndStatusBar_ThenBackToTheSelection()
    {
        var r = Select(await CreateAsync(), "z.txt");
        int big = IndexOf(r, "big");

        r.Chart.HoverAt(big);

        Assert.AreEqual(big, r.Chart.HoveredIndex);
        Assert.AreEqual("big", r.Chart.Hover!.Title);
        Assert.AreEqual("700 B · Focus_FilesFormat(2)", r.Chart.Hover.Details);
        Assert.AreEqual(new StatusDetail("Status_UnderCursor", @"D:\Work\big", "700 B \u00B7 Focus_FilesFormat(2)"), r.StatusDetail);
        Assert.IsTrue(r.Actions.Selection.SequenceEqual([Trees.Find(r.Tree, "z.txt")])); // buttons still act on the selection

        r.Chart.ClearHover();

        Assert.AreEqual(SunburstHitTest.None, r.Chart.HoveredIndex);
        Assert.IsNull(r.Chart.Hover);
        AssertSelected(r, @"D:\Work\z.txt");
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-03")]
    public async Task PointerInsideAFolder_SizeFilesAndDate_NoPercentages()
    {
        var r = await CreateAsync();
        r.NavigateTo(Trees.Find(r.Tree, "big"));
        await r.ChartLoad;

        r.Chart.HoverAt(IndexOf(r, @"big\sub"));
        Assert.AreEqual("100 B · Focus_FilesFormat(1)", r.Chart.Hover!.Details);

        r.Chart.HoverAt(IndexOf(r, @"big\a.bin")); // a file: no count, its date
        Assert.StartsWith("600 B · ", r.Chart.Hover!.Details);
        Assert.DoesNotContain("%", r.Chart.Hover.Details);
        Assert.DoesNotContain("Focus_FilesFormat", r.Chart.Hover.Details);

        r.Chart.HoverAt(SunburstHitTest.Center);
        Assert.AreEqual("big", r.Chart.Hover!.Title);
        Assert.AreEqual("700 B · Focus_FilesFormat(2)", r.Chart.Hover.Details);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-03")]
    public async Task PointerOverCenterOfRoot_SmallItems_Nothing()
    {
        var tree = new FileTree(@"C:\", NodeData.Directory());
        tree.AddChild(tree.Root, "big", NodeData.File(0, 100_000));
        tree.AddChild(tree.Root, "s0", NodeData.File(0, 10));
        tree.AddChild(tree.Root, "s1", NodeData.File(0, 10));
        tree.Complete(attributeHardLinks: false);
        var r = await CreateAsync(tree);

        r.Chart.HoverAt(SunburstHitTest.Center);
        Assert.AreEqual(@"C:\", r.Chart.Hover!.Title);
        Assert.AreEqual("97.7 KB · Focus_FilesFormat(3)", r.Chart.Hover.Details);

        r.Chart.HoverAt(1);
        Assert.AreEqual("Chart_SmallItemsFormat(2)", r.Chart.Hover!.Title);
        Assert.AreEqual("20 B", r.Chart.Hover.Details);

        r.Chart.HoverAt(SunburstHitTest.None);
        Assert.IsNull(r.Chart.Hover);
        r.Chart.HoverAt(99); // outside the layout
        Assert.AreEqual(SunburstHitTest.None, r.Chart.HoveredIndex);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-03")]
    [TestProperty("Requirement", "FR-LIST-01")]
    public async Task RowHover_HighlightsItsSegment_AndFillsTheStatusBar()
    {
        var r = Select(await CreateAsync(), "z.txt");

        r.Chart.HoverRowCommand.Execute(r.Content.Items.Single(i => i.Name == "big"));
        Assert.AreEqual(IndexOf(r, "big"), r.Chart.HoveredIndex);
        Assert.IsNull(r.Chart.Hover);
        Assert.AreEqual("Status_UnderCursor", r.StatusDetail.Label);
        Assert.AreEqual(@"D:\Work\big", r.StatusDetail.Name);
        Assert.IsTrue(r.Actions.Selection.SequenceEqual([Trees.Find(r.Tree, "z.txt")]));

        r.Chart.HoverRowCommand.Execute(r.FolderTree.Rows.Single(t => t.Name == "small"));
        Assert.AreEqual(IndexOf(r, "small"), r.Chart.HoveredIndex);

        r.Chart.HoverRowCommand.Execute(r.FolderTree.Rows[0]); // the root is the focus: the center
        Assert.AreEqual(SunburstHitTest.Center, r.Chart.HoveredIndex);

        r.Chart.HoverRowCommand.Execute(null);
        Assert.AreEqual(SunburstHitTest.None, r.Chart.HoveredIndex);
        AssertSelected(r, @"D:\Work\z.txt");
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-03")]
    public async Task RowStillHovered_AfterFocusChange_ItsSegmentIsFoundInTheNewLayout()
    {
        var r = await CreateAsync();
        var sub = Trees.Find(r.Tree, @"big\sub");
        r.Chart.HoverNode(sub); // the row is not reported again while the pointer stays on it

        r.NavigateTo(Trees.Find(r.Tree, "big"));
        await r.ChartLoad;

        Assert.AreEqual(1, r.Chart.Layout[r.Chart.HoveredIndex].Ring);
        Assert.AreEqual(sub, r.Chart.Layout[r.Chart.HoveredIndex].Node);

        r.Chart.ClearHover();
        r.NavigateTo(r.Tree.Root);
        await r.ChartLoad;
        Assert.AreEqual(SunburstHitTest.None, r.Chart.HoveredIndex); // a row left is not brought back
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-03")]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public async Task PointerHover_WithoutACurrentLayout_ShowsNothing()
    {
        var r = Select(await CreateAsync(), "z.txt");
        r.Tree.SortChildren(SizeMode.Allocated); // the tree moved on: the layout is stale until rebuilt

        r.Chart.HoverAt(SunburstHitTest.Center);
        r.Chart.HoverAt(IndexOf(r, "big"));

        Assert.AreEqual(SunburstHitTest.None, r.Chart.HoveredIndex);
        Assert.IsNull(r.Chart.Hover);
        AssertSelected(r, @"D:\Work\z.txt");

        r.Detach();
        r.Chart.HoverAt(SunburstHitTest.Center); // no layout at all
        Assert.IsNull(r.Chart.Hover);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-03")]
    public async Task FocusChange_ClearsTheHover()
    {
        var r = await CreateAsync();
        r.Chart.HoverAt(IndexOf(r, "big"));

        r.NavigateTo(Trees.Find(r.Tree, "big"));
        await r.ChartLoad;

        Assert.AreEqual(SunburstHitTest.None, r.Chart.HoveredIndex);
        Assert.IsNull(r.Chart.Hover);
        AssertSelected(r, @"D:\Work\big"); // nothing selected: the focus
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-05")]
    [TestProperty("Requirement", "FR-VIZ-01")]
    public async Task FolderChosenInTreeOrBreadcrumbs_ChartAndListsFollow()
    {
        var r = await CreateAsync();

        r.FolderTree.SelectedRow = r.FolderTree.Rows.Single(t => t.Name == "big");
        await Task.WhenAll(r.ChartLoad, r.ContentLoad);
        Assert.AreEqual(Trees.Find(r.Tree, "big"), r.Chart.Layout.Focus);
        Assert.AreSequenceEqual(["a.bin", "sub"], r.Content.Items.Select(i => i.Name));

        r.NavigateToBreadcrumb(1);
        await Task.WhenAll(r.ChartLoad, r.ContentLoad);
        Assert.AreEqual(r.Tree.Root, r.Chart.Layout.Focus);
        Assert.AreEqual(r.Tree.Root, r.FolderTree.SelectedRow!.Id);
    }

    [TestMethod]
    public async Task Detach_ReleasesTheLayout()
    {
        var r = await CreateAsync();

        r.Detach();

        Assert.IsTrue(r.Chart.Layout.IsEmpty);
        Assert.IsTrue(r.Chart.Layout.Focus.IsNone);
    }
}
