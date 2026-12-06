using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Charts;

[TestClass]
public sealed class ChartPaletteTests
{
    private static SunburstSegment Segment(SegmentKind kind, int branch, int ring = 1) =>
        new(NodeId.None, NodeId.None, ring, 0, 10, 1, kind, branch, 1, NodeTraits.None, "s");

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-03")]
    public void Hover_OutlineIsTheThemeTextColor_VeilIsTranslucent()
    {
        Assert.AreEqual(0xE6000000u, ChartPalette.Light.HoverOutline);
        Assert.AreEqual(0xF0FFFFFFu, ChartPalette.Dark.HoverOutline);
        Assert.IsLessThan(0xFFu, ChartPalette.Light.HoverVeil >> 24);
        Assert.IsLessThan(0xFFu, ChartPalette.Dark.HoverVeil >> 24);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public void Branches_GetDifferentColors_DeeperRingsFade()
    {
        var p = ChartPalette.Light;

        Assert.AreEqual(0xFFE69F00u, p.Fill(Segment(SegmentKind.Folder, 0)));
        Assert.AreNotEqual(p.Fill(Segment(SegmentKind.Folder, 0)), p.Fill(Segment(SegmentKind.Folder, 1)));
        Assert.AreNotEqual(p.Fill(Segment(SegmentKind.Folder, 0)), p.Fill(Segment(SegmentKind.Folder, 0, ring: 3)));
        Assert.AreNotEqual(p.Fill(Segment(SegmentKind.Folder, 0)), p.Fill(Segment(SegmentKind.Folder, 7))); // repeated with a shift
        Assert.AreEqual(p.Fill(Segment(SegmentKind.Folder, 0)), p.Fill(Segment(SegmentKind.Folder, 14)));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public void FilesAggregateAndUnaccounted_HaveTheirOwnColors()
    {
        var p = ChartPalette.Dark;

        Assert.AreEqual(p.SmallItems, p.Fill(Segment(SegmentKind.SmallItems, 0)));
        Assert.AreEqual(p.Unaccounted, p.Fill(Segment(SegmentKind.Unaccounted, -1)));
        Assert.AreEqual(p.Fill(Segment(SegmentKind.File, -1)), p.Fill(Segment(SegmentKind.File, 3)));
        Assert.AreEqual(0x80u, p.SmallItems >> 24);
        Assert.AreSame(ChartPalette.Dark, ChartPalette.For(dark: true));
        Assert.AreSame(ChartPalette.Light, ChartPalette.For(dark: false));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-06")]
    public void TextOn_PicksReadableColor()
    {
        var p = ChartPalette.Light;

        Assert.AreEqual(0xFF000000u, p.TextOn(0xFFF0E442)); // yellow
        Assert.AreEqual(0xFFFFFFFFu, p.TextOn(0xFF0072B2)); // blue
        Assert.AreEqual(0xFF000000u, p.TextOn(p.SmallItems)); // semi-transparent gray over white
    }
}
