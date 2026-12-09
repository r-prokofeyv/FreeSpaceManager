using FreeSpaceManager.Core.Categories;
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
    public void Hover_OutlineIsTheThemeTextColor_DimIsTheBackgroundTranslucent()
    {
        Assert.AreEqual(0xE6000000u, ChartPalette.Light.HoverOutline);
        Assert.AreEqual(0xF0FFFFFFu, ChartPalette.Dark.HoverOutline);
        foreach (var palette in new[] { ChartPalette.Light, ChartPalette.Dark })
        {
            Assert.IsLessThan(0xFFu, palette.Dim >> 24);
            Assert.AreEqual(palette.Background & 0x00FFFFFFu, palette.Dim & 0x00FFFFFFu);
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public void Branches_FollowTheApprovedOrder_RepeatShifted_DeeperRingsFade()
    {
        var p = ChartPalette.Light;
        uint[] order = [0xFF0072B2, 0xFFE69F00, 0xFF009E73, 0xFF56B4E9, 0xFFD55E00, 0xFFCC79A7, 0xFFF0E442];

        for (int i = 0; i < order.Length; i++)
        {
            Assert.AreEqual(order[i], p.Fill(Segment(SegmentKind.Folder, i)));
        }

        Assert.AreNotEqual(p.Fill(Segment(SegmentKind.Folder, 0)), p.Fill(Segment(SegmentKind.Folder, 0, ring: 3)));
        Assert.AreNotEqual(p.Fill(Segment(SegmentKind.Folder, 0)), p.Fill(Segment(SegmentKind.Folder, 7))); // repeated with a shift
        Assert.AreEqual(p.Fill(Segment(SegmentKind.Folder, 0)), p.Fill(Segment(SegmentKind.Folder, 14)));
        Assert.AreEqual(order[0], ChartPalette.Dark.Fill(Segment(SegmentKind.Folder, 0))); // the same colors on both themes
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public void FilesAggregateAndUnaccounted_HaveTheirOwnColors()
    {
        var p = ChartPalette.Dark;

        Assert.AreEqual(p.SmallItems, p.Fill(Segment(SegmentKind.SmallItems, 0)));
        Assert.AreEqual(p.Unaccounted, p.Fill(Segment(SegmentKind.Unaccounted, -1)));
        Assert.AreEqual(0xFF484848u, p.Unaccounted);
        Assert.AreEqual(0xFF777777u, p.Fill(Segment(SegmentKind.File, -1)));
        Assert.AreEqual(p.Fill(Segment(SegmentKind.File, -1)), p.Fill(Segment(SegmentKind.File, 3)));
        Assert.AreEqual(0x80u, p.SmallItems >> 24);
        Assert.AreSame(ChartPalette.Dark, ChartPalette.For(dark: true));
        Assert.AreSame(ChartPalette.Light, ChartPalette.For(dark: false));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public void ByType_FileHasItsCategoryColor_FolderIsMuted_NoKeyIsGray()
    {
        var p = ChartPalette.Light;
        var file = Segment(SegmentKind.File, 0) with { Category = FileCategory.Documents };
        var folder = Segment(SegmentKind.Folder, 0) with { Category = FileCategory.Documents };

        Assert.AreEqual(0xFF0072B2u, p.Fill(file, ChartScheme.Type));
        Assert.AreEqual(FileCategoryClassifier.Default.GetColor(FileCategory.Documents), p.Fill(file, ChartScheme.Type));
        Assert.AreEqual(0xFF73B1D5u, p.Fill(folder, ChartScheme.Type)); // 45% toward white
        Assert.AreEqual(0xFFB4B4B4u, p.Fill(Segment(SegmentKind.Folder, 0), ChartScheme.Type));
        Assert.AreEqual(p.SmallItems, p.Fill(Segment(SegmentKind.SmallItems, 0), ChartScheme.Type));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public void ByAge_StepsGoFromPaleToDeep_NoDateIsGray()
    {
        var light = ChartPalette.Light;
        var dark = ChartPalette.Dark;

        Assert.AreEqual(0xFFDBE9FCu, light.Fill(Segment(SegmentKind.File, 0) with { AgeStep = 0 }, ChartScheme.Age));
        Assert.AreEqual(0xFF0051A0u, light.Fill(Segment(SegmentKind.Folder, 0) with { AgeStep = 5 }, ChartScheme.Age));
        Assert.AreEqual(0xFF2B3E57u, dark.Fill(Segment(SegmentKind.File, 0) with { AgeStep = 0 }, ChartScheme.Age));
        Assert.AreEqual(0xFFC3DDFFu, dark.Fill(Segment(SegmentKind.File, 0) with { AgeStep = 9 }, ChartScheme.Age)); // clamped
        Assert.AreEqual(0xFFB4B4B4u, light.Fill(Segment(SegmentKind.File, 0), ChartScheme.Age));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-06")]
    public void TextOn_PicksTheColorWithHigherContrast()
    {
        var p = ChartPalette.Light;

        Assert.AreEqual(0xFF000000u, p.TextOn(0xFFF0E442)); // yellow
        Assert.AreEqual(0xFFFFFFFFu, p.TextOn(0xFF0072B2)); // blue
        Assert.AreEqual(0xFF000000u, p.TextOn(0xFFD55E00)); // vermillion: black 5.4 : 1, white only 3.9 : 1
        Assert.AreEqual(0xFF000000u, p.TextOn(0xFF009E73)); // bluish green: black 6.1 : 1, white only 3.4 : 1
        Assert.AreEqual(0xFF000000u, p.TextOn(p.SmallItems)); // semi-transparent gray over white
        Assert.AreEqual(0xFFFFFFFFu, ChartPalette.Dark.TextOn(ChartPalette.Dark.Unaccounted));
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-UX-01")]
    public void HighContrast_UsesOnlySystemColors_InEveryScheme()
    {
        var p = ChartPalette.HighContrast(window: 0xFF000000, windowText: 0xFFFFFFFF, grayText: 0xFFA6A6A6, highlight: 0xFFD6B4FD);
        var file = Segment(SegmentKind.File, 0) with { Category = FileCategory.Video, AgeStep = 3 };

        Assert.IsTrue(p.IsHighContrast);
        foreach (var scheme in Enum.GetValues<ChartScheme>())
        {
            Assert.AreEqual(0xFF000000u, p.Fill(file, scheme));
            Assert.AreEqual(0xFF000000u, p.Fill(Segment(SegmentKind.SmallItems, 0), scheme));
        }

        Assert.AreEqual(0xFFFFFFFFu, p.TextOn(0xFF000000));
        Assert.AreEqual(0xFFFFFFFFu, p.Hatch);
        Assert.AreEqual(0xFFA6A6A6u, p.Outline);
        Assert.AreEqual(0xFFD6B4FDu, p.Selection);
        Assert.AreEqual(0xFFD6B4FDu, p.HoverOutline);
        Assert.AreEqual(0u, p.Dim >> 24);
        Assert.IsFalse(ChartPalette.Light.IsHighContrast);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public void Selection_IsTheThemeTextColor_OverTheBackground()
    {
        Assert.AreEqual(0xFF000000u, ChartPalette.Light.Selection);
        Assert.AreEqual(0xFFFFFFFFu, ChartPalette.Light.Background);
        Assert.AreEqual(0xFFFFFFFFu, ChartPalette.Dark.Selection);
        Assert.AreEqual(0xFF202020u, ChartPalette.Dark.Background);
        Assert.AreEqual(0xFF000000u, ChartPalette.Light.Text);
    }
}
