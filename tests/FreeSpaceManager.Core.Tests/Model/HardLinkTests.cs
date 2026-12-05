using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Model;

[TestClass]
public sealed class HardLinkTests
{
    private static readonly UInt128 SharedId = new(1, 42);

    private static NodeData Link(long size) =>
        new(size, size, FileAttributeBits.Archive, 0, 0, SharedId, NodeTraits.None);

    /// <summary>C:\ ─ A\x.dll, B\x.dll, b2\x.dll: one link group; plus plain.txt.</summary>
    private static FileTree Build(bool attribute, bool reverseOrder, out NodeId inA, out NodeId inB, out NodeId inB2)
    {
        var tree = new FileTree(@"C:\");
        NodeId a, b, b2;
        if (reverseOrder)
        {
            b2 = tree.AddChild(tree.Root, "b2", NodeData.Directory());
            b = tree.AddChild(tree.Root, "B", NodeData.Directory());
            a = tree.AddChild(tree.Root, "A", NodeData.Directory());
        }
        else
        {
            a = tree.AddChild(tree.Root, "A", NodeData.Directory());
            b = tree.AddChild(tree.Root, "B", NodeData.Directory());
            b2 = tree.AddChild(tree.Root, "b2", NodeData.Directory());
        }

        inB2 = tree.AddChild(b2, "x.dll", Link(4096));
        inB = tree.AddChild(b, "x.dll", Link(4096));
        inA = tree.AddChild(a, "x.dll", Link(4096));
        tree.AddChild(tree.Root, "plain.txt", NodeData.File(10, 4096));
        if (attribute)
        {
            tree.RegisterHardLink(inB2);
            tree.RegisterHardLink(inB);
            tree.RegisterHardLink(inA);
            tree.RegisterHardLink(inA); // repeated registration has no effect
        }

        tree.Complete(attribute);
        return tree;
    }

    private static bool IsDup(FileTree tree, NodeId id) => (tree.GetInfo(id).Flags & NodeTraits.HardLinkDup) != 0;

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-09")]
    public void Attribution_OwnerIsMinimalPath_OthersExcludedFromAggregates()
    {
        var tree = Build(attribute: true, reverseOrder: false, out var inA, out var inB, out var inB2);

        Assert.IsFalse(IsDup(tree, inA));
        Assert.IsTrue(IsDup(tree, inB));
        Assert.IsTrue(IsDup(tree, inB2));
        Assert.AreEqual(inA, tree.GetHardLinkOwner(inB));
        Assert.AreEqual(1, tree.HardLinkGroupCount);
        var root = tree.GetInfo(tree.Root);
        Assert.AreEqual(8192, root.Allocated);
        Assert.AreEqual(4, root.FileCount); // links stay in the file count, but not in the size
        Assert.AreEqual(0, tree.GetInfo(tree.GetParent(inB)).Allocated);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-09")]
    public void Attribution_IsDeterministic_RegardlessOfScanOrder()
    {
        var t1 = Build(true, reverseOrder: false, out var a1, out _, out _);
        var t2 = Build(true, reverseOrder: true, out var a2, out _, out _);

        Assert.AreEqual(@"C:\A\x.dll", t1.GetFullPath(t1.GetHardLinkOwner(a1)));
        Assert.AreEqual(@"C:\A\x.dll", t2.GetFullPath(t2.GetHardLinkOwner(a2)));
        Assert.AreEqual(t1.GetInfo(t1.Root).Allocated, t2.GetInfo(t2.Root).Allocated);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-09")]
    public void WithoutAttribution_EveryLinkCounted()
    {
        var tree = Build(attribute: false, reverseOrder: false, out var inA, out _, out _);

        Assert.AreEqual(4 * 4096, tree.GetInfo(tree.Root).Allocated);
        Assert.AreEqual(NodeId.None, tree.GetHardLinkOwner(inA));
        Assert.IsFalse(tree.HardLinksAttributed);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-09")]
    public void RemoveOwner_TransfersOwnershipToNextMinimalPath()
    {
        var tree = Build(true, false, out var inA, out var inB, out var inB2);
        var dirB = tree.GetParent(inB);

        tree.RemoveSubtree(tree.GetParent(inA));

        // Ordinal, case-insensitive: "C:\b2\x.dll" < "C:\B\x.dll" ('2' = 0x32 < '\' = 0x5C).
        Assert.IsFalse(IsDup(tree, inB2));
        Assert.IsTrue(IsDup(tree, inB));
        Assert.AreEqual(0, tree.GetInfo(dirB).Allocated);
        Assert.AreEqual(4096, tree.GetInfo(tree.GetParent(inB2)).Allocated);
        Assert.AreEqual(8192, tree.GetInfo(tree.Root).Allocated);
        Assert.AreEqual(inB2, tree.GetHardLinkOwner(inB));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-09")]
    public void RemoveDuplicate_DoesNotChangeTotals()
    {
        var tree = Build(true, false, out var inA, out _, out var inB2);

        tree.RemoveSubtree(inB2);

        Assert.AreEqual(8192, tree.GetInfo(tree.Root).Allocated);
        Assert.AreEqual(4096 + 10, tree.GetInfo(tree.Root).Logical);
        Assert.AreEqual(3, tree.GetInfo(tree.Root).FileCount);
        Assert.IsFalse(IsDup(tree, inA));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-09")]
    public void RemoveAllLinks_GroupBecomesEmpty()
    {
        var tree = Build(true, false, out var inA, out var inB, out var inB2);

        tree.RemoveSubtree(inA);
        tree.RemoveSubtree(inB);
        tree.RemoveSubtree(inB2);

        Assert.AreEqual(4096, tree.GetInfo(tree.Root).Allocated);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-11")]
    public void ReplaceSubtree_MergesHardLinkGroups()
    {
        var tree = Build(true, false, out var inA, out var inB, out _);
        var dirA = tree.GetParent(inA);

        // Rescan of C:\A: the link is no longer there; "a0.dll" appeared, another link of the same group.
        var rescan = new FileTree(@"C:\A");
        var a0 = rescan.AddChild(rescan.Root, "a0.dll", Link(4096));
        rescan.RegisterHardLink(a0);
        rescan.Complete(true);

        tree.ReplaceSubtree(dirA, rescan);

        var newOwner = tree.GetHardLinkOwner(inB);
        Assert.AreEqual(@"C:\A\a0.dll", tree.GetFullPath(newOwner));
        Assert.IsTrue(IsDup(tree, inB));
        Assert.AreEqual(4096, tree.GetInfo(dirA).Allocated);
        Assert.AreEqual(8192, tree.GetInfo(tree.Root).Allocated);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-11")]
    public void ReplaceSubtree_LinkMovesToLaterPath_OwnershipMovesToo()
    {
        var tree = Build(true, false, out var inA, out var inB, out var inB2);
        var dirA = tree.GetParent(inA);

        var rescan = new FileTree(@"C:\A");
        rescan.AddChild(rescan.Root, "other.txt", NodeData.File(1, 4096));
        rescan.Complete(true);

        tree.ReplaceSubtree(dirA, rescan);

        Assert.IsFalse(IsDup(tree, inB2));
        Assert.IsTrue(IsDup(tree, inB));
        Assert.AreEqual(4096, tree.GetInfo(dirA).Allocated);
        Assert.AreEqual(3 * 4096, tree.GetInfo(tree.Root).Allocated);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-09")]
    public void ReplaceSubtree_LinkAppearsAtEarlierPath_FormerOwnerBecomesDuplicate()
    {
        // C:\ ─ A\ (empty), Z\x.dll — the only link of the group, so its owner.
        var tree = new FileTree(@"C:\");
        var dirA = tree.AddChild(tree.Root, "A", NodeData.Directory());
        var dirZ = tree.AddChild(tree.Root, "Z", NodeData.Directory());
        var inZ = tree.AddChild(dirZ, "x.dll", Link(4096));
        tree.RegisterHardLink(inZ);
        tree.Complete(true);

        // Rescan of C:\A finds another link of the same group: "C:\A\x.dll" < "C:\Z\x.dll".
        var rescan = new FileTree(@"C:\A");
        rescan.RegisterHardLink(rescan.AddChild(rescan.Root, "x.dll", Link(4096)));
        rescan.Complete(true);

        tree.ReplaceSubtree(dirA, rescan);

        Assert.AreEqual(@"C:\A\x.dll", tree.GetFullPath(tree.GetHardLinkOwner(inZ)));
        Assert.IsTrue(IsDup(tree, inZ));
        Assert.AreEqual(4096, tree.GetInfo(dirA).Allocated);
        Assert.AreEqual(0, tree.GetInfo(dirZ).Allocated);
        Assert.AreEqual(0, tree.GetInfo(dirZ).Logical);
        Assert.AreEqual(4096, tree.GetInfo(tree.Root).Allocated);
        Assert.AreEqual(2, tree.GetInfo(tree.Root).FileCount);
    }

    [TestMethod]
    public void RegisterHardLink_OnDirectory_Throws()
    {
        var tree = new FileTree(@"C:\");
        var d = tree.AddChild(tree.Root, "d", NodeData.Directory());
        Assert.ThrowsExactly<InvalidOperationException>(() => tree.RegisterHardLink(d));
    }
}
