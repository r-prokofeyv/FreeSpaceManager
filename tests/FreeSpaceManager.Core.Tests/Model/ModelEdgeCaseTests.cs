using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Model;

/// <summary>
/// FR-MODEL-02: the model part of the edge cases. Rows that check the chart
/// ("Empty" center, full ring, small-items aggregate) are in the SunburstLayout tests (I5.1).
/// </summary>
[TestClass]
public sealed class ModelEdgeCaseTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-02")]
    public void ZeroSizedFocus_HasZeroAggregates()
    {
        var tree = new FileTree(@"C:\z");
        tree.Complete(false);

        var root = tree.GetInfo(tree.Root);
        Assert.AreEqual(0, root.Allocated);
        Assert.AreEqual(0, root.Logical);
        Assert.AreEqual(0, tree.GetChildCount(tree.Root));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-02")]
    public void EmptyFoldersAndZeroByteFiles_StayInChildren()
    {
        var tree = new FileTree(@"C:\z");
        tree.AddChild(tree.Root, "empty", NodeData.Directory());
        tree.AddChild(tree.Root, "zero.txt", NodeData.File(0, 0));
        tree.AddChild(tree.Root, "data.bin", NodeData.File(10, 4096));
        tree.Complete(false);

        Assert.AreEqual(3, tree.GetChildCount(tree.Root));
        Assert.AreEqual(1, tree.GetInfo(tree.Root).DirCount);
        Assert.AreEqual(2, tree.GetInfo(tree.Root).FileCount);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-02")]
    public void SingleChild_CarriesWholeParentSize()
    {
        var tree = new FileTree(@"C:\z");
        var only = tree.AddChild(tree.Root, "only.bin", NodeData.File(123, 4096));
        tree.Complete(false);

        Assert.AreEqual(tree.GetInfo(tree.Root).Allocated, tree.GetInfo(only).Allocated);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-02")]
    public void FolderOfManySmallObjects_AggregatesExactly()
    {
        var tree = new FileTree(@"C:\z");
        for (int i = 0; i < 10_000; i++)
        {
            tree.AddChild(tree.Root, $"s{i}", NodeData.File(1, 1));
        }

        tree.Complete(false);

        Assert.AreEqual(10_000, tree.GetInfo(tree.Root).Allocated);
        Assert.AreEqual(10_000, tree.GetChildCount(tree.Root));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-02")]
    public void Unaccounted_InLogicalMode_ContributesNothing()
    {
        var tree = new FileTree(@"C:\");
        tree.AddChild(tree.Root, "a", NodeData.File(10, 4096));
        tree.Complete(false);
        var v = tree.SetUnaccounted(1_000_000);

        Assert.AreEqual(0, tree.GetInfo(v).Size(SizeMode.Logical));
        Assert.AreEqual(10, tree.GetInfo(tree.Root).Size(SizeMode.Logical));
        Assert.AreEqual(1_004_096, tree.GetInfo(tree.Root).Size(SizeMode.Allocated));
    }
}
