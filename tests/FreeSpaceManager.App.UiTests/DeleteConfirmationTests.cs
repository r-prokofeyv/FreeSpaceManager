using System.Runtime.InteropServices;

namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// With the Windows delete confirmation off the app asks itself (ADR-019). The test only cancels: nothing is deleted.
/// The file is named <c>FsmTest-&lt;GUID&gt;</c>, so that even a defect can put only the test's own object into the Recycle Bin.
/// </summary>
[TestClass]
public sealed partial class DeleteConfirmationTests
{
    private const uint NoConfirmRecycleMask = 0x8000;
    private const uint NoConfirmRecycleBit = 0x4;

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public void WindowsConfirmationOff_DelAsks_CancelKeepsFile()
    {
        if (Environment.GetEnvironmentVariable("FSM_UI_TESTS") != "1")
        {
            Assert.Inconclusive("UI tests need an interactive desktop and move the mouse: set FSM_UI_TESTS=1.");
        }

        SHGetSettings(out uint flags, NoConfirmRecycleMask);
        if ((flags & NoConfirmRecycleBit) == 0)
        {
            Assert.Inconclusive("The Windows delete confirmation is on: Windows asks, not the app.");
        }

        string file = $"FsmTest-{Guid.NewGuid():D}.bin";
        using var app = new AppSession(file);
        app.Click(file);

        app.PressDelete();
        app.CancelDialog();

        Assert.IsTrue(app.FileExists(file), "Cancel must keep the file");
        Assert.AreEqual(file, app.CardTitle);
    }

    [LibraryImport("shell32.dll")]
    private static partial void SHGetSettings(out uint flags, uint mask);
}
