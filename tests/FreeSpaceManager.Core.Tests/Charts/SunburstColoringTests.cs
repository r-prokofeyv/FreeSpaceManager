using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Charts;

[TestClass]
public sealed class SunburstColoringTests
{
    private static readonly long Now = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();

    public TestContext TestContext { get; set; } = null!;

    private static long DaysAgo(int days) => Now - (days * TimeSpan.TicksPerDay);

    private static NodeData File(long size, int daysAgo, uint attributes = FileAttributeBits.Normal, NodeTraits extra = NodeTraits.None) =>
        new(size, size, attributes, 0, DaysAgo(daysAgo), UInt128.Zero, extra);

    private SunburstLayout Build(FileTree tree, NodeId focus, SunburstOptions? options = null) =>
        SunburstLayout.Build(
            tree,
            focus,
            SizeMode.Allocated,
            options,
            new SunburstColoring(FileCategoryClassifier.Default.MapExtensions(tree), Now),
            TestContext.CancellationToken);

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public void Files_GetTheirCategoryAndAgeStep()
    {
        var tree = new FileTree(@"C:\z");
        var pdf = tree.AddChild(tree.Root, "a.pdf", File(3000, daysAgo: 10));
        var dll = tree.AddChild(tree.Root, "b.dll", File(2000, daysAgo: 400));
        var sys = tree.AddChild(tree.Root, "c.pdf", File(1000, daysAgo: 4000, FileAttributeBits.System));
        tree.Complete(false);

        var layout = Build(tree, tree.Root);

        Assert.IsTrue(layout.HasColorKeys);
        var byNode = Index(layout);
        Assert.AreEqual(FileCategory.Documents, byNode[pdf].Category);
        Assert.AreEqual(0, byNode[pdf].AgeStep);
        Assert.AreEqual(FileCategory.Programs, byNode[dll].Category);
        Assert.AreEqual(3, byNode[dll].AgeStep);
        Assert.AreEqual(FileCategory.System, byNode[sys].Category); // the System attribute wins over the extension
        Assert.AreEqual(5, byNode[sys].AgeStep);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public void Folder_TakesItsLargestCategoryAndNewestFile_FromAllLevels()
    {
        var tree = new FileTree(@"C:\z");
        var top = tree.AddChild(tree.Root, "top", NodeData.Directory());
        tree.AddChild(top, "doc.pdf", File(3000, daysAgo: 900));
        var d0 = tree.AddChild(top, "d0", NodeData.Directory());
        var deep = d0;
        for (int i = 1; i < 6; i++)
        {
            deep = tree.AddChild(deep, $"d{i}", NodeData.Directory()); // deeper than the rings: still counted
        }

        tree.AddChild(deep, "img.psd", File(5000, daysAgo: 3));
        tree.Complete(false);

        var layout = Build(tree, tree.Root, new SunburstOptions(Rings: 3));

        var byNode = Index(layout);
        Assert.AreEqual(FileCategory.Images, byNode[top].Category);
        Assert.AreEqual(0, byNode[top].AgeStep); // the newest file, 3 days
        Assert.AreEqual(FileCategory.Images, byNode[d0].Category);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public void FolderWithoutDatedFiles_UsesItsOwnDate_FileWithoutDateHasNoStep()
    {
        var tree = new FileTree(@"C:\z");
        var old = tree.AddChild(
            tree.Root, "old", new NodeData(0, 0, FileAttributeBits.Directory, 0, DaysAgo(200), UInt128.Zero, NodeTraits.Directory));
        var undated = tree.AddChild(old, "undated.pdf", new NodeData(500, 500, FileAttributeBits.Normal, 0, 0, UInt128.Zero, NodeTraits.None));
        tree.AddChild(tree.Root, "other.pdf", File(500, daysAgo: 1));
        tree.Complete(false);

        var layout = Build(tree, tree.Root);

        var byNode = Index(layout);
        Assert.AreEqual(FileCategory.Documents, byNode[old].Category);
        Assert.AreEqual(2, byNode[old].AgeStep); // 200 days: its own date
        Assert.IsNull(byNode[undated].AgeStep);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public void SmallItemsAndUnaccounted_HaveNoKeys_AndWithoutColoringThereAreNone()
    {
        var tree = new FileTree(@"C:\z");
        tree.AddChild(tree.Root, "big.pdf", File(100_000, daysAgo: 1));
        tree.AddChild(tree.Root, "a.pdf", File(10, daysAgo: 1));
        tree.AddChild(tree.Root, "b.pdf", File(10, daysAgo: 1));
        tree.Complete(false);

        var colored = Build(tree, tree.Root);
        var plain = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        var small = colored[colored.Count - 1];
        Assert.AreEqual(SegmentKind.SmallItems, small.Kind);
        Assert.IsNull(small.Category);
        Assert.IsNull(small.AgeStep);
        Assert.IsFalse(plain.HasColorKeys);
        Assert.IsNull(plain[0].Category);
        Assert.IsNull(plain[0].AgeStep);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public void FocusBelowTheRoot_CountsOnlyItsSubtree()
    {
        var tree = new FileTree(@"C:\z");
        var a = tree.AddChild(tree.Root, "a", NodeData.Directory());
        var inner = tree.AddChild(a, "inner", NodeData.Directory());
        tree.AddChild(inner, "x.pdf", File(100, daysAgo: 1000));
        var b = tree.AddChild(tree.Root, "b", NodeData.Directory());
        tree.AddChild(b, "y.psd", File(1_000_000, daysAgo: 1)); // after the focus slot, outside its subtree
        tree.Complete(false);

        var layout = Build(tree, a);

        var byNode = Index(layout);
        Assert.AreEqual(FileCategory.Documents, byNode[inner].Category);
        Assert.AreEqual(4, byNode[inner].AgeStep); // 1000 days: 2–5 years; "y.psd" of 1 day is outside the focus
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public void Coloring_RejectsNullMap() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new SunburstColoring(null!, Now));

    private static Dictionary<NodeId, SunburstSegment> Index(SunburstLayout layout)
    {
        var map = new Dictionary<NodeId, SunburstSegment>();
        foreach (var segment in layout.Segments)
        {
            if (!segment.Node.IsNone)
            {
                map[segment.Node] = segment;
            }
        }

        return map;
    }
}
