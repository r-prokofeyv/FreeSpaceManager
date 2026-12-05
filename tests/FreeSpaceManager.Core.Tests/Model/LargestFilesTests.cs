using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Model;

[TestClass]
public sealed class LargestFilesTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    /// C:\ ─ big.iso 9000, A\ (a1 500, a2 3000, Deep\ (d1 7000, d2 100)), B\ (b1 3000), Empty\.
    /// Logical = size, Allocated = 10000 - size (reverse order) to check the mode.
    /// </summary>
    private static FileTree Build(out NodeId a)
    {
        var tree = new FileTree(@"C:\");
        tree.AddChild(tree.Root, "big.iso", File(9000));
        a = tree.AddChild(tree.Root, "A", NodeData.Directory());
        tree.AddChild(a, "a1", File(500));
        tree.AddChild(a, "a2", File(3000));
        var deep = tree.AddChild(a, "Deep", NodeData.Directory());
        tree.AddChild(deep, "d1", File(7000));
        tree.AddChild(deep, "d2", File(100));
        var b = tree.AddChild(tree.Root, "B", NodeData.Directory());
        tree.AddChild(b, "b1", File(3000));
        tree.AddChild(tree.Root, "Empty", NodeData.Directory());
        tree.Complete(attributeHardLinks: false, SizeMode.Logical);
        return tree;
    }

    private static NodeData File(long size) => NodeData.File(size, 10000 - size);

    private static NodeId Child(FileTree tree, NodeId parent, string name)
    {
        foreach (var child in tree.GetChildren(parent))
        {
            if (tree.GetName(child).SequenceEqual(name))
            {
                return child;
            }
        }

        throw new InvalidOperationException(name);
    }

    private static string Names(FileTree tree, IReadOnlyList<NodeId> ids) =>
        string.Join("|", ids.Select(id => tree.GetName(id).ToString()));

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public void GetLargestFiles_AllLevels_LargestFirst_EqualSizesByIndex()
    {
        var tree = Build(out _);

        var top = tree.GetLargestFiles(tree.Root, 10, SizeMode.Logical, TestContext.CancellationToken);

        Assert.AreEqual("big.iso|d1|a2|b1|a1|d2", Names(tree, top));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public void GetLargestFiles_LimitsCount_AndKeepsLargest()
    {
        var tree = Build(out _);

        Assert.AreEqual("big.iso|d1|a2", Names(tree, tree.GetLargestFiles(tree.Root, 3, SizeMode.Logical, TestContext.CancellationToken)));
        Assert.AreEqual("big.iso", Names(tree, tree.GetLargestFiles(tree.Root, 1, SizeMode.Logical, TestContext.CancellationToken)));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public void GetLargestFiles_InsideFolder_OnlyItsFiles()
    {
        var tree = Build(out var a);

        Assert.AreEqual("d1|a2|a1|d2", Names(tree, tree.GetLargestFiles(a, 1000, SizeMode.Logical, TestContext.CancellationToken)));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public void GetLargestFiles_OtherSizeMode_SameResultAsFullScan()
    {
        var tree = Build(out _);

        // Children are sorted by Logical; Allocated is in reverse order, so no sibling early exit is allowed.
        Assert.AreEqual("d2|a1|a2|b1", Names(tree, tree.GetLargestFiles(tree.Root, 4, SizeMode.Allocated, TestContext.CancellationToken)));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public void GetLargestFiles_EmptyFolderOrFile_Empty()
    {
        var tree = Build(out _);

        Assert.AreEqual(0, tree.GetLargestFiles(Child(tree, tree.Root, "Empty"), 10, SizeMode.Logical, TestContext.CancellationToken).Count);
        Assert.AreEqual(0, tree.GetLargestFiles(Child(tree, tree.Root, "big.iso"), 10, SizeMode.Logical, TestContext.CancellationToken).Count);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public void GetLargestFiles_EqualSizes_DeterministicAcrossEviction()
    {
        var tree = new FileTree(@"C:\");
        var ids = new List<NodeId>();
        for (int i = 0; i < 20; i++)
        {
            ids.Add(tree.AddChild(tree.Root, $"f{i:00}", NodeData.File(100, 100)));
        }

        tree.Complete(attributeHardLinks: false);

        var top = tree.GetLargestFiles(tree.Root, 5, SizeMode.Allocated, TestContext.CancellationToken);

        CollectionAssert.AreEqual(ids.Take(5).ToList(), top.ToList());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public void GetLargestFiles_SkipsHardLinkDuplicates_AndUnaccounted()
    {
        var shared = new UInt128(1, 7);
        var link = new NodeData(5000, 5000, FileAttributeBits.Archive, 0, 0, shared, NodeTraits.None);
        var tree = new FileTree(@"C:\");
        var a = tree.AddChild(tree.Root, "A", NodeData.Directory());
        var b = tree.AddChild(tree.Root, "B", NodeData.Directory());
        var inA = tree.AddChild(a, "x.dll", link);
        var inB = tree.AddChild(b, "x.dll", link);
        tree.AddChild(tree.Root, "small.txt", NodeData.File(10, 10));
        tree.RegisterHardLink(inA);
        tree.RegisterHardLink(inB);
        tree.Complete(attributeHardLinks: true);
        tree.SetUnaccounted(1_000_000);

        var top = tree.GetLargestFiles(tree.Root, 10, SizeMode.Allocated, TestContext.CancellationToken);

        Assert.AreEqual(2, top.Count);
        Assert.AreEqual(inA, top[0]);
        Assert.AreEqual("small.txt", tree.GetName(top[1]).ToString());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public void GetLargestFiles_AfterRemoval_RemovedFilesGone()
    {
        var tree = Build(out var a);
        var deep = Child(tree, a, "Deep");

        tree.RemoveSubtrees([deep]);

        Assert.AreEqual("big.iso|a2|b1|a1", Names(tree, tree.GetLargestFiles(tree.Root, 10, SizeMode.Logical, TestContext.CancellationToken)));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public void GetLargestFiles_Cancelled_Throws()
    {
        var tree = new FileTree(@"C:\");
        for (int i = 0; i < 70_000; i++)
        {
            tree.AddChild(tree.Root, $"f{i}", NodeData.File(i, i));
        }

        tree.Complete(attributeHardLinks: false);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => tree.GetLargestFiles(tree.Root, 100_000, SizeMode.Allocated, cts.Token));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public void GetLargestFiles_InvalidArguments_Throw()
    {
        var tree = Build(out _);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tree.GetLargestFiles(tree.Root, 0, SizeMode.Logical, TestContext.CancellationToken));
        Assert.ThrowsExactly<ArgumentException>(() => tree.GetLargestFiles(NodeId.None, 10, SizeMode.Logical, TestContext.CancellationToken));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public void GetRelativePath_BelowAncestor()
    {
        var tree = Build(out var a);
        var d1 = tree.GetLargestFiles(a, 1, SizeMode.Logical, TestContext.CancellationToken)[0];
        var deep = tree.GetParent(d1);

        Assert.AreEqual(@"Deep\d1", tree.GetRelativePath(d1, a));
        Assert.AreEqual("Deep", tree.GetRelativePath(deep, a));
        Assert.AreEqual(@"A\Deep", tree.GetRelativePath(deep, tree.Root));
        Assert.AreEqual(string.Empty, tree.GetRelativePath(a, a));
        Assert.ThrowsExactly<ArgumentException>(() => tree.GetRelativePath(a, deep));
    }
}
