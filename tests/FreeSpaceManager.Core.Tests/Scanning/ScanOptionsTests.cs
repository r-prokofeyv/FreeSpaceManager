using FreeSpaceManager.Core.Scanning;

namespace FreeSpaceManager.Core.Tests.Scanning;

[TestClass]
public sealed class ScanOptionsTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-09")]
    public void Defaults_HardLinksOff_ByNamePreferred()
    {
        // ADR-007 (решение владельца 2026-11-21): учёт ссылок по умолчанию выключен; при включении — Auto (ByName, иначе ByHandle).
        var options = new ScanOptions();
        Assert.IsFalse(options.CountHardLinks);
        Assert.AreEqual(HardLinkMethod.Auto, options.HardLinkMethod);
    }
}
