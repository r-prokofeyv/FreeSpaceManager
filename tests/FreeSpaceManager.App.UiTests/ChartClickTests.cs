using static FreeSpaceManager.App.UiTests.ChartFixture;

namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// Clicks on the sunburst with the real mouse (I5.3, FR-VIZ-04, UX-06): into a folder, up through the center, a double click,
/// a file. The scanned folder — <see cref="ChartFixture"/>.
/// </summary>
[TestClass]
public sealed class ChartClickTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public void FolderClick_ZoomsIn_CenterClick_GoesUp_ChartStaysDrawn()
    {
        var (folder, _, _) = CreateFolder();
        using (folder)
        {
            using var app = ScanDrawn(folder);

            app.ClickChart(90, ring: 1);
            app.WaitFocus(A, FocusTimeout);
            Assert.IsTrue(app.IsChartDrawn(), "the chart is drawn after zooming into a folder");

            app.ClickChart(0, ring: 0);
            app.WaitFocus(Path.GetFileName(folder.LocalPath), FocusTimeout);
            Assert.IsTrue(app.IsChartDrawn(), "the chart is drawn after going up");
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public void DoubleClickOnFolder_GoesOneLevelOnly()
    {
        var (folder, _, _) = CreateFolder();
        using (folder)
        {
            using var app = ScanDrawn(folder);

            app.ClickChart(90, ring: 1, clicks: 2);

            app.WaitFocus(A, FocusTimeout);
            AppSession.Settle();
            Assert.AreEqual(A, app.FocusName, "the second click of a double click does not go into " + A1);
            Assert.IsTrue(app.IsChartDrawn());
        }
    }

    /// <summary>Control for <see cref="AppSession.IsChartDrawn"/>: a folder of empty files has no rings (FR-MODEL-02).</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-02")]
    public void EmptyFolder_HasNoRings()
    {
        using var folder = TestFolder.InTemp();
        folder.AddFile(TestFolder.NewName(), 0);
        using var app = AppSession.Scan(folder.LocalPath);
        AppSession.Settle();

        Assert.IsFalse(app.IsChartDrawn(), "no rings for a zero-sized folder");
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public void FileClick_SelectsIt_FocusStays()
    {
        var (folder, file, _) = CreateFolder();
        using (folder)
        {
            using var app = ScanDrawn(folder);

            app.ClickChart(330, ring: 1);

            Assert.AreEqual(file, app.SelectedName(), "the status bar names the clicked file");
            Assert.AreEqual(Path.GetFileName(folder.LocalPath), app.FocusName);
            Assert.IsTrue(app.IsChartDrawn());
        }
    }
}
