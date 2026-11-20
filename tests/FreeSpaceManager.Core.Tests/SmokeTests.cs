using FreeSpaceManager.Core;

namespace FreeSpaceManager.Core.Tests;

[TestClass]
public sealed class SmokeTests
{
    [TestMethod]
    [TestProperty("Requirement", "NFR-BUILD-01")]
    public void Version_IsSemVerFromBuildProps()
    {
        Assert.AreEqual("0.1.0", AppInfo.Version);
    }
}
