using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Model;

/// <summary>Batch removal after deletion (FR-ACT-09, FR-MODEL-01; ARC-05).</summary>
[TestClass]
public sealed class RemoveSubtreesTests
{
    // C:\
    // ├─ A\ (a1 500, a2 400, Sub\ (x 300))
    // ├─ B\ (b1 700)
    // └─ c.txt 600
    private static FileTree Build(out NodeId a, out NodeId a1, out NodeId a2, out NodeId inner, out NodeId b, out NodeId c)
    {
        var tree = new FileTree(@"C:\");
        a = tree.AddChild(tree.Root, "A", NodeData.Directory());
        a1 = tree.AddChild(a, "a1", NodeData.File(500, 500));
        a2 = tree.AddChild(a, "a2", NodeData.File(400, 400));
        inner = tree.AddChild(a, "Sub", NodeData.Directory());
        tree.AddChild(inner, "x", NodeData.File(300, 300));
        b = tree.AddChild(tree.Root, "B", NodeData.Directory());
        tree.AddChild(b, "b1", NodeData.File(700, 700));
        c = tree.AddChild(tree.Root, "c.txt", NodeData.File(600, 600));
        tree.Complete(attributeHardLinks: false);
        return tree;
    }

    private static string Children(FileTree tree, NodeId id)
    {
        var names = new List<string>();
        foreach (var child in tree.GetChildren(id))
        {
            names.Add(tree.GetName(child).ToString());
        }

        return string.Join("|", names);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public void Batch_AncestorsDecreaseByExactlyRemoved_OneVersion()
    {
        var tree = Build(out var a, out var a1, out _, out var inner, out _, out var c);
        Assert.AreEqual("A|B|c.txt", Children(tree, tree.Root)); // A 1200, B 700, c 600
        long version = tree.ModelVersion;

        var result = tree.RemoveSubtrees([a1, inner, c]);

        Assert.AreEqual(new RemovalResult(3, 1400, 1400), result);
        Assert.AreEqual(400, tree.GetInfo(a).Allocated);
        Assert.AreEqual(1, tree.GetInfo(a).FileCount);
        Assert.AreEqual(0, tree.GetInfo(a).DirCount);
        var root = tree.GetInfo(tree.Root);
        Assert.AreEqual(1100, root.Allocated);
        Assert.AreEqual(2, root.FileCount);
        Assert.AreEqual(2, root.DirCount);
        Assert.AreEqual(version + 1, tree.ModelVersion);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public void Batch_ChildrenResortedAlongAncestors()
    {
        var tree = Build(out _, out var a1, out var a2, out _, out _, out _);

        tree.RemoveSubtrees([a1, a2]);

        Assert.AreEqual("B|c.txt|A", Children(tree, tree.Root)); // A 300: drops below B 700 and c.txt 600
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public void NestedAndInvalidIds_Skipped()
    {
        var tree = Build(out var a, out var a1, out _, out var inner, out _, out var c);
        tree.RemoveSubtree(c);

        var result = tree.RemoveSubtrees([a1, a, inner, c, NodeId.None]);

        Assert.AreEqual(new RemovalResult(1, 1200, 1200), result);
        Assert.IsFalse(tree.IsValid(a1));
        Assert.AreEqual("B", Children(tree, tree.Root));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public void NothingToRemove_VersionUnchanged()
    {
        var tree = Build(out _, out _, out _, out _, out _, out var c);
        tree.RemoveSubtree(c);
        long version = tree.ModelVersion;

        Assert.AreEqual(default, tree.RemoveSubtrees([c]));
        Assert.AreEqual(default, tree.RemoveSubtrees([]));
        Assert.AreEqual(version, tree.ModelVersion);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public void Root_Throws()
    {
        var tree = Build(out _, out var a1, out _, out _, out _, out _);

        Assert.ThrowsExactly<InvalidOperationException>(() => tree.RemoveSubtrees([a1, tree.Root]));
        Assert.IsTrue(tree.IsValid(a1));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public void HardLinks_RemainingLinkTakesOwnership_FreedIsZero()
    {
        // C:\ ─ A\x.dll, B\x.dll (one file, two links), plus Z\big 100.
        var tree = new FileTree(@"C:\");
        var dirA = tree.AddChild(tree.Root, "A", NodeData.Directory());
        var dirB = tree.AddChild(tree.Root, "B", NodeData.Directory());
        var dirZ = tree.AddChild(tree.Root, "Z", NodeData.Directory());
        var link = new NodeData(4096, 4096, FileAttributeBits.Archive, 0, 0, new UInt128(1, 7), NodeTraits.None);
        var inA = tree.AddChild(dirA, "x.dll", link);
        var inB = tree.AddChild(dirB, "x.dll", link);
        tree.AddChild(dirZ, "big", NodeData.File(100, 100));
        tree.RegisterHardLink(inA);
        tree.RegisterHardLink(inB);
        tree.Complete(attributeHardLinks: true);
        Assert.AreEqual("A|Z|B", Children(tree, tree.Root)); // B's link is the duplicate: 0 bytes

        var result = tree.RemoveSubtrees([dirA]);

        Assert.AreEqual(0, result.Allocated); // the file data stays reachable through B
        Assert.AreEqual(4096, tree.GetInfo(dirB).Allocated);
        Assert.AreEqual(inB, tree.GetHardLinkOwner(inB));
        Assert.AreEqual("B|Z", Children(tree, tree.Root)); // B now carries the size and is re-sorted
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public void FindDescendant_ByRelativePath_CaseInsensitive()
    {
        var tree = Build(out var a, out _, out _, out var inner, out _, out _);
        var x = tree.FindDescendant(a, @"sub\X");

        Assert.AreEqual(inner, tree.GetParent(x));
        Assert.AreEqual(a, tree.FindDescendant(a, string.Empty));
        Assert.AreEqual(NodeId.None, tree.FindDescendant(a, @"SUB\missing"));
        Assert.AreEqual(NodeId.None, tree.FindDescendant(tree.Root, @"c.txt\deeper"));
    }
}
