using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Charts;

/// <summary>Keyboard moves across the segments, <see cref="SunburstNavigation"/> (UX-09, FR-VIZ-07).</summary>
[TestClass]
public sealed class SunburstKeyboardTests
{
    /// <summary>root: "a" (folder: "x" folder with "deep" folder with "f", plus "y" file), "b" file, 3 tiny files (merged).</summary>
    private sealed record Sample(SunburstLayout Layout, int A, int X, int Deep, int Y, int B, int Small);

    private static Sample Build()
    {
        var tree = new FileTree(@"C:\z");
        var a = tree.AddChild(tree.Root, "a", NodeData.Directory());
        var x = tree.AddChild(a, "x", NodeData.Directory());
        var deep = tree.AddChild(x, "deep", NodeData.Directory());
        tree.AddChild(deep, "f", NodeData.File(0, 50_000));
        var y = tree.AddChild(a, "y", NodeData.File(0, 30_000));
        var b = tree.AddChild(tree.Root, "b", NodeData.File(0, 20_000));
        for (int i = 0; i < 3; i++)
        {
            tree.AddChild(tree.Root, $"t{i}", NodeData.File(0, 10));
        }

        tree.Complete(attributeHardLinks: false);
        var layout = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, new SunburstOptions(Rings: 3));
        int small = -1;
        for (int i = 0; i < layout.Count; i++)
        {
            if (layout[i].Kind == SegmentKind.SmallItems)
            {
                small = i;
            }
        }

        Assert.IsGreaterThanOrEqualTo(0, small, "the tiny files are merged");
        return new Sample(layout, layout.IndexOf(a), layout.IndexOf(x), layout.IndexOf(deep), layout.IndexOf(y), layout.IndexOf(b), small);
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public void First_IsTheLargestChildOfTheFocus()
    {
        var s = Build();

        Assert.AreEqual(s.A, SunburstNavigation.First(s.Layout));
        Assert.AreEqual(SunburstHitTest.None, SunburstNavigation.First(SunburstLayout.Empty));
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public void Adjacent_WrapsAroundTheRing_SkippingMergedItems()
    {
        var s = Build();

        Assert.AreEqual(s.B, SunburstNavigation.Adjacent(s.Layout, s.A, 1));
        Assert.AreEqual(s.A, SunburstNavigation.Adjacent(s.Layout, s.B, 1), "past the last segment — back to the first, not to \"N small items\"");
        Assert.AreEqual(s.B, SunburstNavigation.Adjacent(s.Layout, s.A, -1));
        Assert.AreEqual(s.Y, SunburstNavigation.Adjacent(s.Layout, s.X, 1));
        Assert.AreEqual(s.X, SunburstNavigation.Adjacent(s.Layout, s.Y, 1));
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public void Adjacent_OnlySegmentOfItsRing_StaysThere()
    {
        var s = Build();

        Assert.AreEqual(s.Deep, SunburstNavigation.Adjacent(s.Layout, s.Deep, 1));
        Assert.AreEqual(s.Deep, SunburstNavigation.Adjacent(s.Layout, s.Deep, -1));
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public void Parent_IsTheContainingFolder_RingOneGoesToTheCenter()
    {
        var s = Build();

        Assert.AreEqual(s.X, SunburstNavigation.Parent(s.Layout, s.Deep));
        Assert.AreEqual(s.A, SunburstNavigation.Parent(s.Layout, s.Y));
        Assert.AreEqual(SunburstHitTest.Center, SunburstNavigation.Parent(s.Layout, s.A));
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public void FirstChild_OfAFolder_NoneForAFileOrTheLastRing()
    {
        var s = Build();

        Assert.AreEqual(s.X, SunburstNavigation.FirstChild(s.Layout, s.A));
        Assert.AreEqual(s.Deep, SunburstNavigation.FirstChild(s.Layout, s.X));
        Assert.AreEqual(SunburstHitTest.None, SunburstNavigation.FirstChild(s.Layout, s.Deep), "the last ring");
        Assert.AreEqual(SunburstHitTest.None, SunburstNavigation.FirstChild(s.Layout, s.B), "a file");
        Assert.AreEqual(SunburstHitTest.None, SunburstNavigation.FirstChild(s.Layout, s.Small), "merged items");
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public void IndexOutsideTheLayout_IsNone()
    {
        var s = Build();

        foreach (int index in new[] { SunburstHitTest.None, SunburstHitTest.Center, s.Layout.Count })
        {
            Assert.AreEqual(SunburstHitTest.None, SunburstNavigation.Adjacent(s.Layout, index, 1));
            Assert.AreEqual(SunburstHitTest.None, SunburstNavigation.Parent(s.Layout, index));
            Assert.AreEqual(SunburstHitTest.None, SunburstNavigation.FirstChild(s.Layout, index));
        }

        Assert.AreEqual(SunburstHitTest.None, SunburstNavigation.Adjacent(s.Layout, s.A, 0));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public void OnlyFoldersAndFiles_AreSelectable()
    {
        var s = Build();

        Assert.IsTrue(SunburstNavigation.IsSelectable(s.Layout[s.A]));
        Assert.IsTrue(SunburstNavigation.IsSelectable(s.Layout[s.B]));
        Assert.IsFalse(SunburstNavigation.IsSelectable(s.Layout[s.Small]));
    }
}
