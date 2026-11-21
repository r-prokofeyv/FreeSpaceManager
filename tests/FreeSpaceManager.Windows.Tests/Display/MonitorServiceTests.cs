using FreeSpaceManager.Windows.Display;

namespace FreeSpaceManager.Windows.Tests.Display;

[TestClass]
public sealed class MonitorServiceTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-SET-01")]
    public void GetMonitors_HasPrimaryWithWorkAreaAndScale()
    {
        var monitors = MonitorService.GetMonitors();
        if (monitors.Count == 0)
        {
            Assert.Inconclusive("No interactive desktop (service session).");
        }

        var primary = monitors.Single(m => m.IsPrimary);
        Assert.IsGreaterThan(0, primary.WorkArea.Width);
        Assert.IsGreaterThan(0, primary.WorkArea.Height);
        Assert.IsGreaterThanOrEqualTo(1.0, primary.Scale);
    }
}
