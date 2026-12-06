using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Charts;

/// <summary>Hover path and the segment of a list row (FR-VIZ-03).</summary>
[TestClass]
public sealed class SunburstHighlightTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    /// root: "a" (folder: "x" folder with "deep" folder with "f", plus "y"), "b" file, 3 tiny files (merged), "zero" (0 B).
    /// Two rings, so "deep" and "f" are beyond the chart.
    /// </summary>
    private sealed record Sample(FileTree Tree, SunburstLayout Layout, NodeId A, NodeId X, NodeId Deep, NodeId F, NodeId Y, NodeId B, NodeId Tiny, NodeId Zero);

    private static Sample Build()
    {
        var tree = new FileTree(@"C:\z");
        var a = tree.AddChild(tree.Root, "a", NodeData.Directory());
        var x = tree.AddChild(a, "x", NodeData.Directory());
        var deep = tree.AddChild(x, "deep", NodeData.Directory());
        var f = tree.AddChild(deep, "f", NodeData.File(0, 50_000));
        var y = tree.AddChild(a, "y", NodeData.File(0, 30_000));
        var b = tree.AddChild(tree.Root, "b", NodeData.File(0, 20_000));
        var tiny = tree.AddChild(tree.Root, "t0", NodeData.File(0, 10));
        tree.AddChild(tree.Root, "t1", NodeData.File(0, 10));
        var zero = tree.AddChild(tree.Root, "zero", NodeData.File(0, 0));
        tree.Complete(attributeHardLinks: false);
        var layout = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, new SunburstOptions(Rings: 3));
        return new Sample(tree, layout, a, x, deep, f, y, b, tiny, zero);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-03")]
    public void PathToCenter_GoesFromTheSegmentToRingOne()
    {
        var s = Build();
        int deep = s.Layout.IndexOf(s.Deep);
        Span<int> path = stackalloc int[8];

        int count = SunburstHighlight.PathToCenter(s.Layout, deep, path);

        Assert.AreEqual(3, count);
        Assert.AreEqual(deep, path[0]);
        Assert.AreEqual(s.Layout.IndexOf(s.X), path[1]);
        Assert.AreEqual(s.Layout.IndexOf(s.A), path[2]);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-03")]
    public void PathToCenter_RingOne_IsOnlyItself_NoneIsEmpty_BufferIsRespected()
    {
        var s = Build();
        Span<int> path = stackalloc int[2];

        Assert.AreEqual(1, SunburstHighlight.PathToCenter(s.Layout, s.Layout.IndexOf(s.B), path));
        Assert.AreEqual(0, SunburstHighlight.PathToCenter(s.Layout, SunburstHitTest.None, path));
        Assert.AreEqual(0, SunburstHighlight.PathToCenter(s.Layout, SunburstHitTest.Center, path));
        Assert.AreEqual(2, SunburstHighlight.PathToCenter(s.Layout, s.Layout.IndexOf(s.Deep), path));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-03")]
    public void Locate_OwnSegment_Focus_SmallItems_DeepestDrawnAncestor()
    {
        var s = Build();

        Assert.AreEqual(s.Layout.IndexOf(s.Y), SunburstHighlight.Locate(s.Layout, s.Tree, s.Y));
        Assert.AreEqual(SunburstHitTest.Center, SunburstHighlight.Locate(s.Layout, s.Tree, s.Tree.Root));
        int small = SunburstHighlight.Locate(s.Layout, s.Tree, s.Tiny);
        Assert.AreEqual(SegmentKind.SmallItems, s.Layout[small].Kind);
        Assert.AreEqual(s.Layout.IndexOf(s.Deep), SunburstHighlight.Locate(s.Layout, s.Tree, s.F)); // ring 4 does not exist
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-03")]
    public void Locate_NotDrawn_OutsideFocus_StaleOrEmptyLayout_IsNone()
    {
        var s = Build();
        var inA = SunburstLayout.Build(s.Tree, s.A, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(SunburstHitTest.None, SunburstHighlight.Locate(s.Layout, s.Tree, s.Zero));
        Assert.AreEqual(SunburstHitTest.None, SunburstHighlight.Locate(inA, s.Tree, s.B));
        Assert.AreEqual(SunburstHitTest.None, SunburstHighlight.Locate(inA, s.Tree, s.Tree.Root));
        Assert.AreEqual(SunburstHitTest.None, SunburstHighlight.Locate(SunburstLayout.Empty, s.Tree, s.Y));
        Assert.AreEqual(SunburstHitTest.None, SunburstHighlight.Locate(s.Layout, s.Tree, NodeId.None));

        s.Tree.SortChildren(SizeMode.Allocated); // bumps the model version: the layout is stale
        Assert.AreEqual(SunburstHitTest.None, SunburstHighlight.Locate(s.Layout, s.Tree, s.Y));
    }
}
