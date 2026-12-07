namespace FreeSpaceManager.App.UiTests;

/// <summary>The rail (UX-02): "Disks" and back to the kept result; no menu item or file action runs.</summary>
[TestClass]
public sealed class NavigationTests
{
    private const string File = "alpha.bin";

    [TestMethod]
    [TestProperty("Requirement", "UX-02")]
    public void Disks_HidesTheResultAndItsKeys_Analysis_BringsItBack()
    {
        using var app = new AppSession(File);
        app.Click(File);
        string focus = app.FocusName;

        app.Invoke("RailDisks");
        Assert.IsTrue(app.IsStartScreen);
        app.Press(Mouse.Delete);

        // The hidden result keeps its selection: Del must not reach it.
        Assert.IsFalse(app.IsDialogOpen, "Del on the start screen asked about the hidden selection");
        Assert.AreEqual("(no other windows)", app.DumpWindows());
        Assert.IsTrue(app.FileExists(File));

        app.Invoke("RailAnalysis");
        Assert.AreEqual(focus, app.FocusName);
        Assert.IsTrue(app.IsSelected(File), "the kept result keeps the selection");
    }
}
