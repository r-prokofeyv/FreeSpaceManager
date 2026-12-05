using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Categories;

[TestClass]
public sealed class CategoryTotalsTests
{
    private const string TableJson = """
        { "version": 1, "categories": [
            { "id": "Video", "color": "#102030", "extensions": ["mp4"] },
            { "id": "Documents", "color": "#AABBCC", "extensions": ["pdf"] } ] }
        """;

    public TestContext TestContext { get; set; } = null!;

    /// <summary>C:\ ─ a.mp4 100, sys.mp4 40 (System), b.mp4 20, c.pdf 7, x.txt 5, noext 1.</summary>
    private CategoryTotals Build()
    {
        var tree = new FileTree(@"C:\");
        tree.AddChild(tree.Root, "a.mp4", NodeData.File(100, 4096));
        tree.AddChild(tree.Root, "sys.mp4", NodeData.File(40, 4096) with { Attributes = FileAttributeBits.System });
        tree.AddChild(tree.Root, "b.mp4", NodeData.File(20, 4096));
        tree.AddChild(tree.Root, "c.pdf", NodeData.File(7, 4096));
        tree.AddChild(tree.Root, "x.txt", NodeData.File(5, 4096));
        tree.AddChild(tree.Root, "noext", NodeData.File(1, 4096));
        tree.Complete(attributeHardLinks: false);
        var totals = tree.GetFileTotals(tree.Root, SizeMode.Logical, TestContext.CancellationToken);
        var map = FileCategoryClassifier.FromJson(TableJson).MapExtensions(tree);
        return new CategoryTotals(totals, map);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void SystemFiles_CountedApart_FromTheirExtensionCategory()
    {
        var totals = Build();

        Assert.AreEqual(120, totals.Size(FileCategory.Video));
        Assert.AreEqual(2, totals.Count(FileCategory.Video));
        Assert.AreEqual(40, totals.Size(FileCategory.System));
        Assert.AreEqual(1, totals.Count(FileCategory.System));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void EveryExtension_GoesToItsCategory_TotalIsTheSumOfAllFiles()
    {
        var totals = Build();

        Assert.AreEqual(7, totals.Size(FileCategory.Documents));
        Assert.AreEqual(1, totals.Count(FileCategory.Documents));
        Assert.AreEqual(6, totals.Size(FileCategory.Other));
        Assert.AreEqual(2, totals.Count(FileCategory.Other));
        Assert.AreEqual(0, totals.Size(FileCategory.Audio));
        Assert.AreEqual(0, totals.Count(FileCategory.Audio));
        Assert.AreEqual(173, totals.TotalSize);
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        var tree = new FileTree(@"C:\");
        tree.Complete(attributeHardLinks: false);
        var totals = tree.GetFileTotals(tree.Root, SizeMode.Logical, TestContext.CancellationToken);

        Assert.ThrowsExactly<ArgumentNullException>(() => new CategoryTotals(null!, []));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CategoryTotals(totals, null!));
    }
}
