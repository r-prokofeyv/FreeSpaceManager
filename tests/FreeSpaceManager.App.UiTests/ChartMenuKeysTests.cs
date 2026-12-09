using static FreeSpaceManager.App.UiTests.ChartFixture;

namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// Object menu and keys on the sunburst with the real mouse and keyboard (I5.5, FR-VIZ-08, UX-09); no menu item is invoked.
/// The scanned folder — <see cref="ChartFixture"/>.
/// </summary>
[TestClass]
public sealed class ChartMenuKeysTests
{
    private static readonly string[] ChartMenuItems = ["ChartMenuOpen", "ChartMenuShowInExplorer", "ChartMenuCopyPath", "ChartMenuDelete", "ChartMenuProperties"];

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public void RightClickOnAFolder_MenuActsOnIt_FocusStays()
    {
        var (folder, _, _) = CreateFolder();
        using (folder)
        {
            using var app = ScanDrawn(folder);

            app.RightClickChart(90, ring: 1);

            Assert.AreEqual(A, app.SelectedName(), "the menu and the status bar act on the folder under the pointer");
            Assert.IsTrue(app.MenuItemsEnabled(ChartMenuItems).Values.All(enabled => enabled), "every item applies to a folder");
            app.CloseMenu();
            Assert.AreEqual(Path.GetFileName(folder.LocalPath), app.FocusName, "a right click does not zoom");
            Assert.AreEqual(A, app.SelectedName());
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public void RightClickOnTheCenter_MenuActsOnTheFocus_DeleteUnavailable()
    {
        var (folder, file, _) = CreateFolder();
        using (folder)
        {
            using var app = ScanDrawn(folder);
            app.ClickChart(330, ring: 1);
            Assert.AreEqual(file, app.SelectedName(), "precondition: a file is selected");

            app.RightClickChart(0, ring: 0);

            Assert.AreEqual(folder.LocalPath, app.SelectedName(), "the scan root is titled by its path");
            Assert.IsFalse(app.MenuItemsEnabled(["ChartMenuDelete"])["ChartMenuDelete"], "the scan root cannot be deleted (UX-08)");
            app.CloseMenu();
            Assert.AreEqual(folder.LocalPath, app.SelectedName());
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public void ShiftF10_OpensTheMenuForTheKeyboardSelection()
    {
        var (folder, _, _) = CreateFolder();
        using (folder)
        {
            using var app = ScanDrawn(folder);
            app.ClickChart(330, ring: 1);
            app.PointAtChartCorner();
            app.Press(Mouse.Left); // keyboard selection: folder "B"

            app.OpenMenuByKeyboard();

            Assert.AreEqual(B, app.SelectedName());
            Assert.IsTrue(app.MenuItemsEnabled(["ChartMenuShowInExplorer"])["ChartMenuShowInExplorer"]);
            app.CloseMenu();
            Assert.AreEqual(Path.GetFileName(folder.LocalPath), app.FocusName);
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public void Arrows_MoveTheSelection_EnterGoesIntoAFolder()
    {
        var (folder, file, inB) = CreateFolder();
        using (folder)
        {
            using var app = ScanDrawn(folder);
            app.ClickChart(330, ring: 1); // selects the file and gives the chart keyboard focus
            Assert.AreEqual(file, app.SelectedName());

            app.Press(Mouse.Left);
            Assert.AreEqual(B, app.SelectedName(), "← — the previous segment on the ring");
            app.Press(Mouse.Down);
            Assert.AreEqual(inB, app.SelectedName(), "↓ — the first child");
            app.Press(Mouse.Up);
            Assert.AreEqual(B, app.SelectedName(), "↑ — the parent");
            Assert.AreEqual(Path.GetFileName(folder.LocalPath), app.FocusName, "arrows do not zoom");

            app.Press(Mouse.Enter);
            app.WaitFocus(B, FocusTimeout);
            Assert.IsTrue(app.IsChartDrawn());
        }
    }
}
