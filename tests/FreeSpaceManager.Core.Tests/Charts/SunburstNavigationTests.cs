using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Charts;

/// <summary><see cref="SunburstLayout.SmallChildren"/> and <see cref="SunburstTransition"/> (FR-VIZ-02, FR-VIZ-04).</summary>
[TestClass]
public sealed class SunburstNavigationTests
{
    private const double Tolerance = 1e-6;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-02")]
    public void SmallChildren_AreTheMembersOfTheRingOneAggregate()
    {
        var tree = new FileTree(@"C:\z");
        tree.AddChild(tree.Root, "big.bin", NodeData.File(100_000, 100_000));
        tree.AddChild(tree.Root, "zero.txt", NodeData.File(0, 0));
        var small = Enumerable.Range(0, 5).Select(i => tree.AddChild(tree.Root, $"s{i}", NodeData.File(10, 10))).ToHashSet();
        tree.Complete(false);

        var layout = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);
        var members = SunburstLayout.SmallChildren(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        var aggregate = layout.Ring(1).ToArray().Single(s => s.Kind == SegmentKind.SmallItems);
        Assert.AreEqual(aggregate.ItemCount, members.Count);
        Assert.IsTrue(small.SetEquals(members));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-02")]
    public void SmallChildren_LoneSmallChildKeepsItsSegment()
    {
        var tree = new FileTree(@"C:\z");
        tree.AddChild(tree.Root, "big.bin", NodeData.File(100_000, 100_000));
        tree.AddChild(tree.Root, "tiny.bin", NodeData.File(10, 10));
        tree.Complete(false);

        Assert.IsEmpty(SunburstLayout.SmallChildren(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-02")]
    public void SmallChildren_OfAFileOrEmptyFolder_IsEmpty()
    {
        var tree = new FileTree(@"C:\z");
        var file = tree.AddChild(tree.Root, "a.bin", NodeData.File(10, 10));
        var empty = tree.AddChild(tree.Root, "empty", NodeData.Directory());
        tree.Complete(false);

        Assert.IsEmpty(SunburstLayout.SmallChildren(tree, file, SizeMode.Allocated));
        Assert.IsEmpty(SunburstLayout.SmallChildren(tree, empty, SizeMode.Allocated));
        Assert.IsEmpty(SunburstLayout.SmallChildren(tree, NodeId.None, SizeMode.Allocated));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public void Transition_IntoAFolder_GrowsItsArcToTheWholeCircle()
    {
        var (tree, a, _) = TwoFolders();
        var from = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);
        var to = SunburstLayout.Build(tree, a, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        var transition = SunburstTransition.Between(from, to);

        Assert.IsNotNull(transition);
        Assert.IsTrue(transition.ZoomIn);
        Assert.AreSame(from, transition.Source);
        var folder = from[from.IndexOf(a)];

        // Start: drawn as it is.
        Assert.IsTrue(transition.Map(folder, 0, out double start, out double sweep, out double inner, out double outer));
        Assert.AreEqual(folder.StartAngle, start, Tolerance);
        Assert.AreEqual(folder.Sweep, sweep, Tolerance);
        Assert.AreEqual(0, inner, Tolerance);
        Assert.AreEqual(1, outer, Tolerance);

        // End: the folder is the center, its child is ring 1 over the whole circle, the sibling is squeezed out.
        Assert.IsFalse(transition.Map(folder, 1, out _, out _, out _, out _));
        var child = from.Ring(2).ToArray().Single(s => tree.GetParent(s.Node) == a);
        Assert.IsTrue(transition.Map(child, 1, out start, out sweep, out inner, out outer));
        Assert.AreEqual(0, start, Tolerance);
        Assert.AreEqual(360, sweep, Tolerance);
        Assert.AreEqual(0, inner, Tolerance);
        Assert.AreEqual(1, outer, Tolerance);
        var sibling = from.Ring(1).ToArray().Single(s => s.Node != a);
        Assert.IsFalse(transition.Map(sibling, 1, out _, out _, out _, out _));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public void Transition_Up_ShrinksTheOldFocusBackToItsArc()
    {
        var (tree, a, _) = TwoFolders();
        var inner = SunburstLayout.Build(tree, a, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);
        var outer = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        var transition = SunburstTransition.Between(inner, outer);

        Assert.IsNotNull(transition);
        Assert.IsFalse(transition.ZoomIn);
        Assert.AreSame(outer, transition.Source);
        var folder = outer[outer.IndexOf(a)];
        Assert.IsFalse(transition.Map(folder, 0, out _, out _, out _, out _)); // starts as the center
        Assert.IsTrue(transition.Map(folder, 1, out double start, out double sweep, out _, out double ringOuter));
        Assert.AreEqual(folder.StartAngle, start, Tolerance);
        Assert.AreEqual(folder.Sweep, sweep, Tolerance);
        Assert.AreEqual(1, ringOuter, Tolerance);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public void Transition_HalfWay_IsBetweenTheEnds()
    {
        var (tree, a, _) = TwoFolders();
        var from = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);
        var to = SunburstLayout.Build(tree, a, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);
        var transition = SunburstTransition.Between(from, to)!;
        var folder = from[from.IndexOf(a)];

        Assert.IsTrue(transition.Map(folder, 0.5, out _, out double sweep, out double inner, out double outer));
        Assert.IsTrue(sweep > folder.Sweep && sweep < 360);
        Assert.AreEqual(0, inner, Tolerance);
        Assert.AreEqual(0.5, outer, Tolerance);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public void Transition_IsNone_ForUnrelatedFoldersOrAnotherModelVersion()
    {
        var (tree, a, b) = TwoFolders();
        var layoutA = SunburstLayout.Build(tree, a, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);
        var layoutB = SunburstLayout.Build(tree, b, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);
        var root = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        Assert.IsNull(SunburstTransition.Between(layoutA, layoutB));
        Assert.IsNull(SunburstTransition.Between(root, root));
        Assert.IsNull(SunburstTransition.Between(SunburstLayout.Empty, root));

        tree.RemoveSubtrees([b]);
        var changed = SunburstLayout.Build(tree, a, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);
        Assert.IsNull(SunburstTransition.Between(root, changed));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public void Ease_IsEaseOut()
    {
        Assert.AreEqual(0, SunburstTransition.Ease(0), Tolerance);
        Assert.AreEqual(1, SunburstTransition.Ease(1), Tolerance);
        Assert.AreEqual(0.875, SunburstTransition.Ease(0.5), Tolerance);
        Assert.AreEqual(1, SunburstTransition.Ease(2), Tolerance);
    }

    /// <summary>Root with folders "a" (60%, one file) and "b" (40%, one file).</summary>
    private static (FileTree Tree, NodeId A, NodeId B) TwoFolders()
    {
        var tree = new FileTree(@"C:\z");
        var a = tree.AddChild(tree.Root, "a", NodeData.Directory());
        tree.AddChild(a, "a.bin", NodeData.File(6000, 6000));
        var b = tree.AddChild(tree.Root, "b", NodeData.Directory());
        tree.AddChild(b, "b.bin", NodeData.File(4000, 4000));
        tree.Complete(false);
        return (tree, a, b);
    }
}
