using FreeSpaceManager.Core.Scanning;

namespace FreeSpaceManager.Core.Tests.Scanning;

[TestClass]
public sealed class ScanOptionsTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-09")]
    public void Defaults_HardLinksOff_ByNamePreferred()
    {
        // ADR-007 (owner's decision 2026-11-21): link accounting is off by default; when on, Auto (ByName, otherwise ByHandle).
        var options = new ScanOptions();
        Assert.IsFalse(options.CountHardLinks);
        Assert.AreEqual(HardLinkMethod.Auto, options.HardLinkMethod);
    }
}
