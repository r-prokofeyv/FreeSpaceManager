namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// The context menu acts on the row under the pointer (FR-VIZ-08): a right click must not drop the selection, otherwise
/// "Delete" applies to the open folder.
/// </summary>
[TestClass]
public sealed class ContextMenuSelectionTests
{
    private const string First = "alpha.bin";
    private const string Second = "bravo.bin";
    private const string Third = "charlie.bin";

    [ClassInitialize]
    public static void RequireOptIn(TestContext context)
    {
        if (Environment.GetEnvironmentVariable("FSM_UI_TESTS") != "1")
        {
            Assert.Inconclusive("UI tests need an interactive desktop and move the mouse: set FSM_UI_TESTS=1.");
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public void RightClickOnSelectedRow_KeepsSelection()
    {
        using var app = new AppSession(First, Second, Third);
        app.Click(Second);
        Assert.AreEqual(Second, app.CardTitle, "precondition: left click selects the file");

        app.RightClick(Second);

        Assert.IsTrue(app.IsSelected(Second), "the row lost its selection");
        Assert.AreEqual(Second, app.CardTitle);
        app.CloseMenu();
        Assert.AreEqual(Second, app.CardTitle);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public void RightClickOnOtherRow_SelectsOnlyIt()
    {
        using var app = new AppSession(First, Second, Third);
        app.Click(First);

        app.RightClick(Third);

        Assert.IsTrue(app.IsSelected(Third));
        Assert.IsFalse(app.IsSelected(First));
        Assert.AreEqual(Third, app.CardTitle);
        app.CloseMenu();
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public void RightClickInsideMultiSelection_KeepsAllRows()
    {
        using var app = new AppSession(First, Second, Third);
        app.Click(First);
        app.ControlClick(Second);
        string title = app.CardTitle;

        app.RightClick(Second);

        Assert.IsTrue(app.IsSelected(First), "first row lost its selection");
        Assert.IsTrue(app.IsSelected(Second), "second row lost its selection");
        Assert.AreEqual(title, app.CardTitle);
        app.CloseMenu();
    }

    /// <summary>The reported bug: nothing selected, so the card and "Delete" meant the open folder.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public void RightClickWithNothingSelected_SelectsTheRow()
    {
        using var app = new AppSession(First, Second, Third);

        app.RightClick(Second);

        Assert.IsTrue(app.IsSelected(Second));
        Assert.AreEqual(Second, app.CardTitle);
        app.CloseMenu();
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public void ShiftF10_OnFocusedUnselectedRow_SelectsIt()
    {
        using var app = new AppSession(First, Second, Third);
        app.Click(First);

        app.OpenMenuOnNextRowByKeyboard();

        Assert.IsTrue(app.IsSelected(Second));
        Assert.AreEqual(Second, app.CardTitle);
        app.CloseMenu();
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public void LargeFiles_RightClickOnOtherRow_SelectsIt()
    {
        using var app = new AppSession(First, Second, Third);
        app.SelectTab("LargeFilesTab");
        app.Click(First, AppSession.LargeFilesList);

        app.RightClick(Third, AppSession.LargeFilesList);

        Assert.IsTrue(app.IsSelected(Third, AppSession.LargeFilesList));
        Assert.AreEqual(Third, app.CardTitle);
        app.CloseMenu();
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public void FolderTree_RightClickOnOtherFolder_ActsOnIt()
    {
        using var app = new AppSession(First);

        app.RightClick(AppSession.Subfolder, AppSession.FolderTree);

        Assert.AreEqual(AppSession.Subfolder, app.CardTitle);
        app.CloseMenu();
    }
}
