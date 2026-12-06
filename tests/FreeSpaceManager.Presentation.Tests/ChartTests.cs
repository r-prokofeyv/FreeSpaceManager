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
    public async Task Detach_ReleasesTheLayout()
    {
        var r = await CreateAsync();

        r.Detach();

        Assert.IsTrue(r.Chart.Layout.IsEmpty);
        Assert.IsTrue(r.Chart.Layout.Focus.IsNone);
    }
}
