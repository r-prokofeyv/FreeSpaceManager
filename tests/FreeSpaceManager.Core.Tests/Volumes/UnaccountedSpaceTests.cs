using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Core.Volumes;

namespace FreeSpaceManager.Core.Tests.Volumes;

[TestClass]
public sealed class UnaccountedSpaceTests
{
    private static VolumeInfo Volume(long total, long free) =>
        new(@"C:\", VolumeStatus.Ready, 0, DriveKind.Fixed, StorageKind.Ssd, "System", "NTFS", 0x1234, 4096, total, free, free);

    private static FileTree Tree(params long[] allocated)
    {
        var tree = new FileTree(@"C:\", NodeData.Directory());
        for (int i = 0; i < allocated.Length; i++)
        {
            tree.AddChild(tree.Root, $"f{i}", NodeData.File(allocated[i], allocated[i]));
        }

        tree.Complete(attributeHardLinks: false);
        return tree;
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        var tree = Tree(1);
        Assert.ThrowsExactly<ArgumentNullException>(() => UnaccountedSpace.Apply(null!, Volume(10, 5)));
        Assert.ThrowsExactly<ArgumentNullException>(() => UnaccountedSpace.Apply(tree, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => UnaccountedSpace.IsVolumeRoot(null!, @"C:\"));
        Assert.ThrowsExactly<ArgumentNullException>(() => UnaccountedSpace.IsVolumeRoot(@"C:\", null!));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    [DataRow(1000L, 600L, 400L, true)]
    [DataRow(1000L, 1000L, 0L, false)]
    [DataRow(1000L, 1200L, -200L, false)]
    public void Calculate_ShownOnlyWhenPositive(long used, long scanned, long difference, bool shown)
    {
        var result = UnaccountedSpace.Calculate(used, scanned);
        Assert.AreEqual(difference, result.Difference);
        Assert.AreEqual(shown, result.Shown);
        Assert.AreEqual(!shown, result.NeedsWarning);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public void Apply_AddsVirtualNode_AllocatedOnly_AndIsIdempotent()
    {
        var tree = Tree(300, 200);
        var volume = Volume(total: 2000, free: 1000); // used 1000

        var first = UnaccountedSpace.Apply(tree, volume);
        Assert.AreEqual(500, first.Difference);
        var node = tree.UnaccountedNode;
        Assert.IsFalse(node.IsNone);
        var info = tree.GetInfo(node);
        Assert.AreEqual(500, info.Allocated);
        Assert.AreEqual(0, info.Logical);
        Assert.IsTrue((info.Flags & NodeTraits.Virtual) != 0);
        var root = tree.GetInfo(tree.Root);
        Assert.AreEqual(1000, root.Allocated);
        Assert.AreEqual(500, root.Logical);
        Assert.AreEqual(2, root.FileCount);

        var second = UnaccountedSpace.Apply(tree, volume);
        Assert.AreEqual(500, second.Difference);
        Assert.AreEqual(1000, tree.GetInfo(tree.Root).Allocated);

        // Space was freed (e.g. after a deletion): the node is recalculated.
        var third = UnaccountedSpace.Apply(tree, Volume(total: 2000, free: 1300));
        Assert.AreEqual(200, third.Difference);
        Assert.AreEqual(700, tree.GetInfo(tree.Root).Allocated);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public void Apply_NonPositive_RemovesNode()
    {
        var tree = Tree(300, 200);
        UnaccountedSpace.Apply(tree, Volume(total: 2000, free: 1000));
        var result = UnaccountedSpace.Apply(tree, Volume(total: 2000, free: 1600)); // used 400 < 500
        Assert.AreEqual(-100, result.Difference);
        Assert.IsTrue(result.NeedsWarning);
        Assert.IsTrue(tree.UnaccountedNode.IsNone);
        Assert.AreEqual(500, tree.GetInfo(tree.Root).Allocated);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public void Apply_UnavailableVolume_Throws()
    {
        var tree = Tree(1);
        Assert.ThrowsExactly<ArgumentException>(() => UnaccountedSpace.Apply(tree, VolumeInfo.Unavailable(@"C:\", VolumeStatus.Timeout, 0)));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    [DataRow(@"C:\", @"C:\", true)]
    [DataRow(@"c:", @"C:\", true)]
    [DataRow(@"C:\Users", @"C:\", false)]
    [DataRow(@"D:\Mount\Vol", @"D:\Mount\Vol\", true)]
    [DataRow(@"\\server\share\", @"\\server\share\", true)]
    public void IsVolumeRoot(string scanRoot, string volumeRoot, bool expected)
    {
        Assert.AreEqual(expected, UnaccountedSpace.IsVolumeRoot(scanRoot, volumeRoot));
    }
}
