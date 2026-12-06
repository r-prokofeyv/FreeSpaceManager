namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// Clicks on the sunburst with the real mouse (I5.3, FR-VIZ-04, UX-06): into a folder, up through the center, a double click,
/// a file. Everything lives in <c>%TEMP%\FsmCheck-&lt;GUID&gt;</c>.
/// Layout of the scanned folder: "A" 50% (its only child — folder "A1"), "B" 33%, a file 17% → ring 1: A [0°, 180°),
/// B [180°, 300°), the file [300°, 360°).
/// </summary>
[TestClass]
public sealed class ChartClickTests
{
    private const string A = "A";
    private const string A1 = "A1";
    private const string B = "B";
    private static readonly TimeSpan FocusTimeout = TimeSpan.FromSeconds(10);

    private static (TestFolder Folder, string File) CreateFolder()
    {
        var folder = TestFolder.InTemp();
        folder.AddFolder(A);
        folder.AddFolder(Path.Combine(A, A1));
        folder.AddFile(Path.Combine(A, A1, TestFolder.NewName()), 300_000);
        folder.AddFolder(B);
        folder.AddFile(Path.Combine(B, TestFolder.NewName()), 200_000);
        string file = Path.GetFileName(folder.AddFile(TestFolder.NewName(), 100_000));
        return (folder, file);
    }

    /// <summary>Scans <paramref name="folder"/> and waits for the rings.</summary>
    private static AppSession ScanDrawn(TestFolder folder)
    {
        var app = AppSession.Scan(folder.LocalPath);
        try
        {
            return AppSession.WaitFor(() => app.IsChartDrawn() ? app : null, "chart drawn after the scan");
        }
        catch
        {
            app.Dispose(); // the caller never gets it
            throw;
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public void FolderClick_ZoomsIn_CenterClick_GoesUp_ChartStaysDrawn()
    {
        var (folder, _) = CreateFolder();
        using (folder)
        {
            using var app = ScanDrawn(folder);

            app.ClickChart(90, ring: 1);
            app.WaitFocus(A, FocusTimeout);
            Assert.IsTrue(app.IsChartDrawn(), "the chart is drawn after zooming into a folder");

            app.ClickChart(0, ring: 0);
            app.WaitFocus(folder.LocalPath, FocusTimeout);
            Assert.IsTrue(app.IsChartDrawn(), "the chart is drawn after going up");
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-04")]
    public void DoubleClickOnFolder_GoesOneLevelOnly()
    {
        var (folder, _) = CreateFolder();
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
        var (folder, file) = CreateFolder();
        using (folder)
        {
            using var app = ScanDrawn(folder);

            app.ClickChart(330, ring: 1);

            Assert.AreEqual(file, app.CardTitle, "the \"Selected\" card shows the clicked file");
            Assert.AreEqual(folder.LocalPath, app.FocusName);
            Assert.IsTrue(app.IsChartDrawn());
        }
    }
}
