namespace FreeSpaceManager.App.UiTests;

/// <summary>The title bar switch (UX-02): "Disks" and back to the kept result; no menu item or file action runs.</summary>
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

    [TestMethod]
    [TestProperty("Requirement", "UX-02")]
    public void StartScreen_HasNoResultCommands_AndTheirKeysDoNothing()
    {
        using var app = new AppSession(File);
        app.Click(File);
        string[] resultCommands = [.. AppSession.CommandButtons, "RescanButton", "TreeToggleButton"];
        foreach (string command in resultCommands)
        {
            Assert.IsTrue(app.IsShown(command), command);
        }

        app.Invoke("RailDisks");

        foreach (string command in resultCommands)
        {
            Assert.IsFalse(app.IsShown(command), command);
        }

        Assert.IsTrue(app.IsShown("BrowseButton"), "\"Analyze folder…\" stays on Disks");
        app.Press(Mouse.Delete);
        app.Press(Mouse.Enter);
        app.Press(Mouse.F5);
        PressWith(app, Mouse.Control, Mouse.E);
        PressWith(app, Mouse.Alt, Mouse.Enter);

        Assert.IsTrue(app.IsStartScreen, "F5 rescanned from the start screen");
        Assert.IsFalse(app.IsDialogOpen, "a key reached the hidden selection");
        Assert.AreEqual("(no other windows)", app.DumpWindows());
        Assert.IsTrue(app.FileExists(File));
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public void Analysis_BackspaceAndAltUpGoUp_AltEnterShowsProperties()
    {
        using var app = new AppSession(File);
        string root = app.FocusName;

        app.DoubleClick(AppSession.Subfolder);
        Assert.AreNotEqual(root, app.FocusName, "double click did not go into the folder");
        app.Press(Mouse.Back);
        app.WaitFocus(root);

        app.DoubleClick(AppSession.Subfolder);
        PressWith(app, Mouse.Alt, Mouse.Up);
        app.WaitFocus(root);

        // From the chart: a focused row of "Contents" takes Enter and Alt+Enter itself.
        app.ClickChart(20, 1);
        Assert.AreEqual(File, app.SelectedName());
        PressWith(app, Mouse.Alt, Mouse.Enter);
        var cancel = app.WaitWindowsButton(TimeSpan.FromSeconds(10), "2"); // IDCANCEL of the Windows properties window
        AppSession.PressButton(cancel);
    }

    private static void PressWith(AppSession app, byte modifier, byte key)
    {
        Mouse.KeyDown(modifier);
        try
        {
            app.Press(key);
        }
        finally
        {
            Mouse.KeyRelease(modifier);
        }
    }
}
