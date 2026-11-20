using FreeSpaceManager.Windows;

namespace FreeSpaceManager.Windows.Tests;

[TestClass]
public sealed class SmokeTests
{
    [TestMethod]
    public void CsWin32_GeneratedPInvoke_Works()
    {
        Assert.AreEqual((uint)Environment.ProcessId, ProcessInfo.CurrentProcessId);
    }
}
