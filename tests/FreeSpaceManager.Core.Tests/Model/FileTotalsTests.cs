using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Model;

[TestClass]
public sealed class FileTotalsTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>C:\ ─ a.mp4 100, sys.mp4 40 (System), A\ (b.MP4 10, c.txt 5, link.txt — hard link duplicate), noext 1.</summary>
    private static FileTree Build(out NodeId a)
    {
        var tree = new FileTree(@"C:\");
        tree.AddChild(tree.Root, "a.mp4", NodeData.File(100, 200));
        tree.AddChild(tree.Root, "sys.mp4", NodeData.File(40, 80) with { Attributes = FileAttributeBits.System });
        a = tree.AddChild(tree.Root, "A", NodeData.Directory());
        tree.AddChild(a, "b.MP4", NodeData.File(10, 20));
        var link = new NodeData(5, 10, FileAttributeBits.Archive, 0, 0, new UInt128(1, 7), NodeTraits.None);
        tree.RegisterHardLink(tree.AddChild(a, "c.txt", link));
        tree.RegisterHardLink(tree.AddChild(a, "link.txt", link));
        tree.AddChild(tree.Root, "noext", NodeData.File(1, 2));
        tree.Complete(attributeHardLinks: true, SizeMode.Logical);
        tree.SetUnaccounted(1_000_000);
        return tree;
    }

    private static int Ext(FileTree tree, string ext)
    {
        for (int i = 0; i < tree.ExtensionCount; i++)
        {
            if (tree.GetExtensionAt(i) == ext)
            {
                return i;
            }
        }

        throw new InvalidOperationException(ext);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void GetFileTotals_PerExtension_SystemSeparately_SkipsHardLinkDup()
    {
        var tree = Build(out _);
        int mp4 = Ext(tree, "mp4");
        int txt = Ext(tree, "txt");

        var totals = tree.GetFileTotals(tree.Root, SizeMode.Logical, TestContext.CancellationToken);

        Assert.AreEqual(tree.ExtensionCount, totals.ExtensionCount);
        Assert.AreEqual(150, totals.Size(mp4));
        Assert.AreEqual(3, totals.Count(mp4));
        Assert.AreEqual(40, totals.SystemSize(mp4));
        Assert.AreEqual(1, totals.SystemCount(mp4));
        Assert.AreEqual(5, totals.Size(txt));
        Assert.AreEqual(1, totals.Count(txt));
        Assert.AreEqual(1, totals.Size(0));
        Assert.AreEqual(300, tree.GetFileTotals(tree.Root, SizeMode.Allocated, TestContext.CancellationToken).Size(mp4));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void GetFileTotals_InsideFolder_OnlyItsFiles()
    {
        var tree = Build(out var a);

        var totals = tree.GetFileTotals(a, SizeMode.Logical, TestContext.CancellationToken);

        Assert.AreEqual(10, totals.Size(Ext(tree, "mp4")));
        Assert.AreEqual(0, totals.SystemCount(Ext(tree, "mp4")));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void GetFileTotals_AfterRemoval_SkipsRemovedSubtree()
    {
        var tree = Build(out var a);

        tree.RemoveSubtree(a);
        var totals = tree.GetFileTotals(tree.Root, SizeMode.Logical, TestContext.CancellationToken);

        Assert.AreEqual(140, totals.Size(Ext(tree, "mp4")));
        Assert.AreEqual(0, totals.Count(Ext(tree, "txt")));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void GetLargestFiles_Filter_OnlyMatchingFiles()
    {
        var tree = Build(out _);
        int mp4 = Ext(tree, "mp4");

        var ids = tree.GetLargestFiles(tree.Root, 10, SizeMode.Logical, (ext, attributes) => ext == mp4 && (attributes & FileAttributeBits.System) == 0, TestContext.CancellationToken);

        Assert.AreEqual("a.mp4|b.MP4", string.Join("|", ids.Select(id => tree.GetName(id).ToString())));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void GetFileTotals_Cancelled_Throws()
    {
        var tree = new FileTree(@"C:\");
        for (int i = 0; i < 70_000; i++)
        {
            tree.AddChild(tree.Root, $"f{i}.bin", NodeData.File(1, 1));
        }

        tree.Complete(attributeHardLinks: false);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => tree.GetFileTotals(tree.Root, SizeMode.Logical, cts.Token));
    }
}
