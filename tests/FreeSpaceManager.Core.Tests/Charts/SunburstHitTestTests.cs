using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Charts;

[TestClass]
public sealed class SunburstHitTestTests
{
    // 216 × 216 box: radius 100, center circle 30, ring width 14 (5 rings).
    private static readonly SunburstGeometry Geometry = SunburstGeometry.Fit(216, 216, 5);

    /// <summary>Ring 1: "a" folder 0–270° with "x" inside (ring 2), "b" file 270–360°.</summary>
    private static (SunburstLayout Layout, NodeId A, NodeId B, NodeId X) Build()
    {
        var tree = new FileTree(@"C:\z");
        var a = tree.AddChild(tree.Root, "a", NodeData.Directory());
        var x = tree.AddChild(a, "x", NodeData.File(0, 3000));
        var b = tree.AddChild(tree.Root, "b", NodeData.File(0, 1000));
        tree.Complete(false);
        return (SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated), a, b, x);
    }

    private static int Hit(SunburstLayout layout, double angle, double radius)
    {
        var (x, y) = Geometry.PointAt(angle, radius);
        return SunburstHitTest.Find(layout, Geometry, x, y);
    }

    [TestMethod]
    public void Fit_CentersTheChart()
    {
        Assert.AreEqual(108, Geometry.CenterX, 1e-9);
        Assert.AreEqual(108, Geometry.CenterY, 1e-9);
        Assert.AreEqual(30, Geometry.CenterRadius, 1e-9);
        Assert.AreEqual(14, Geometry.RingWidth, 1e-9);
        Assert.AreEqual(100, Geometry.Radius, 1e-9);
        Assert.AreEqual(44, Geometry.InnerRadius(2), 1e-9);
        Assert.AreEqual(58, Geometry.OuterRadius(2), 1e-9);
    }

    [TestMethod]
    public void Fit_TooSmall_IsEmpty()
    {
        var tiny = SunburstGeometry.Fit(10, 10, 5);
        Assert.IsTrue(tiny.IsEmpty);
        Assert.AreEqual(SunburstHitTest.None, SunburstHitTest.Find(Build().Layout, tiny, 5, 5));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-03")]
    public void Point_FindsRingAndSegment()
    {
        var (layout, a, b, x) = Build();

        Assert.AreEqual(a, layout[Hit(layout, 10, 37)].Node);
        Assert.AreEqual(a, layout[Hit(layout, 269.9, 37)].Node);
        Assert.AreEqual(b, layout[Hit(layout, 270.1, 37)].Node);
        Assert.AreEqual(b, layout[Hit(layout, 359.9, 37)].Node);
        Assert.AreEqual(x, layout[Hit(layout, 100, 50)].Node);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-03")]
    public void Point_InCenter_OrOutside_OrOnEmptyArc()
    {
        var (layout, _, _, _) = Build();

        Assert.AreEqual(SunburstHitTest.Center, Hit(layout, 0, 10));
        Assert.AreEqual(SunburstHitTest.None, Hit(layout, 0, 101));
        Assert.AreEqual(SunburstHitTest.None, Hit(layout, 300, 50)); // "b" is a file: nothing in ring 2 there
        Assert.AreEqual(SunburstHitTest.None, Hit(layout, 10, 70)); // ring 3 is not in the layout
    }

    [TestMethod]
    public void AngleOf_IsClockwiseFrom12()
    {
        Assert.AreEqual(0, SunburstHitTest.AngleOf(0, -1), 1e-9);
        Assert.AreEqual(90, SunburstHitTest.AngleOf(1, 0), 1e-9);
        Assert.AreEqual(180, SunburstHitTest.AngleOf(0, 1), 1e-9);
        Assert.AreEqual(270, SunburstHitTest.AngleOf(-1, 0), 1e-9);
    }
}
