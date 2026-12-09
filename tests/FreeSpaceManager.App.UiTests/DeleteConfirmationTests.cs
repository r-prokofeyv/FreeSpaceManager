namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// With the Windows delete confirmation off the app asks itself (ADR-019). The test only cancels: nothing is deleted.
/// The file is named <c>FsmTest-&lt;GUID&gt;</c>, so that even a defect can put only the test's own object into the Recycle Bin.
/// </summary>
[TestClass]
public sealed class DeleteConfirmationTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public void WindowsConfirmationOff_DelAsks_CancelKeepsFile()
    {
        AppSession.RequireUiTests();
        if (WindowsShell.ConfirmsRecycle)
        {
            Assert.Inconclusive("The Windows delete confirmation is on: Windows asks, not the app.");
        }

        string file = $"FsmTest-{Guid.NewGuid():D}.bin";
        using var app = new AppSession(file);
        app.Click(file);

        app.PressDelete();
        app.CancelDialog();

        Assert.IsTrue(app.FileExists(file), "Cancel must keep the file");
        Assert.AreEqual(file, app.SelectedName());
    }
}
