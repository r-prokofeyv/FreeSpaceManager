using FreeSpaceManager.Core.Windowing;

namespace FreeSpaceManager.Core.Tests.Windowing;

[TestClass]
public sealed class WindowPlacementTests
{
    // Primary: 1920×1080 at 150%, work area excludes a 48 px taskbar. On the right: 2560×1440 at 100%.
    private static readonly MonitorArea Primary = new(new PixelRect(0, 0, 1920, 1032), 1.5, IsPrimary: true);
    private static readonly MonitorArea Right = new(new PixelRect(1920, 0, 2560, 1400), 1.0, IsPrimary: false);

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-01")]
    public void ToDip_DividesByScale()
    {
        var dip = WindowPlacement.ToDip(new PixelRect(150, 300, 1500, 1200), 1.5);
        Assert.AreEqual(new DipRect(100, 200, 1000, 800), dip);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => WindowPlacement.ToDip(default, 0));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-01")]
    public void Restore_OnPrimary_RoundTrips()
    {
        var physical = new PixelRect(150, 300, 1500, 900);
        var dip = WindowPlacement.ToDip(physical, Primary.Scale);
        Assert.AreEqual(physical, WindowPlacement.Restore(dip, [Primary, Right]));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-01")]
    public void Restore_OnSecondMonitorWithOtherDpi_RoundTrips()
    {
        var physical = new PixelRect(2100, 100, 1600, 1000);
        var dip = WindowPlacement.ToDip(physical, Right.Scale);
        Assert.AreEqual(physical, WindowPlacement.Restore(dip, [Primary, Right]));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-01")]
    public void Restore_MonitorDisconnected_MovesToPrimaryCenter()
    {
        var dip = WindowPlacement.ToDip(new PixelRect(2100, 100, 1200, 900), Right.Scale);
        var restored = WindowPlacement.Restore(dip, [Primary])!.Value;
        Assert.AreEqual(new PixelRect(0, 0, 1800, 1032).Width, restored.Width); // 1200 DIP × 1,5 = 1800
        Assert.AreEqual(1032, restored.Height); // 1350 > work area → clipped
        Assert.AreEqual(60, restored.X);
        Assert.AreEqual(0, restored.Y);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-01")]
    public void Restore_TitleAboveWorkArea_MovesToPrimary()
    {
        var restored = WindowPlacement.Restore(new DipRect(100, -500, 800, 600), [Primary])!.Value;
        Assert.IsGreaterThanOrEqualTo(0, restored.Y);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-01")]
    public void Restore_MostlyOffscreen_OnlyCornerVisible_MovesToPrimary()
    {
        // Title bar visible by 20 physical pixels (< 100 DIP): treated as invisible.
        var restored = WindowPlacement.Restore(new DipRect(1900 / 1.5, 10, 800, 600), [Primary])!.Value;
        Assert.IsLessThan(1920, restored.Right);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-01")]
    public void Restore_EnforcesMinimumSize720x520()
    {
        var restored = WindowPlacement.Restore(new DipRect(10, 10, 100, 100), [Primary])!.Value;
        Assert.AreEqual(1080, restored.Width);
        Assert.AreEqual(780, restored.Height);
        Assert.AreEqual((1080, 780), WindowPlacement.MinSize(1.5));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-01")]
    public void Restore_Unusable_ReturnsNull()
    {
        Assert.IsNull(WindowPlacement.Restore(new DipRect(0, 0, 0, 100), [Primary]));
        Assert.IsNull(WindowPlacement.Restore(new DipRect(double.NaN, 0, 800, 600), [Primary]));
        Assert.IsNull(WindowPlacement.Restore(new DipRect(0, 0, 800, 600), []));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-01")]
    public void Restore_NoPrimaryFlag_UsesFirstMonitor()
    {
        var m = Primary with { IsPrimary = false };
        var restored = WindowPlacement.Restore(new DipRect(-5000, -5000, 800, 600), [m])!.Value;
        Assert.IsGreaterThanOrEqualTo(0, restored.X);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-01")]
    public void PixelRect_Intersect()
    {
        var a = new PixelRect(0, 0, 10, 10);
        Assert.AreEqual(new PixelRect(5, 5, 5, 5), a.Intersect(new PixelRect(5, 5, 10, 10)));
        Assert.AreEqual(default, a.Intersect(new PixelRect(20, 20, 5, 5)));
    }
}
