namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// The folder the chart UI tests scan, in <c>%TEMP%\FsmCheck-&lt;GUID&gt;</c>: "A" 50% (its only child — folder "A1"), "B" 33%
/// (one file), a file 17% → ring 1: A [0°, 180°), B [180°, 300°), the file [300°, 360°).
/// </summary>
internal static class ChartFixture
{
    public const string A = "A";
    public const string A1 = "A1";
    public const string B = "B";

    public static readonly TimeSpan FocusTimeout = TimeSpan.FromSeconds(10);

    public static (TestFolder Folder, string File, string FileInB) CreateFolder()
    {
        var folder = TestFolder.InTemp();
        folder.AddFolder(A);
        folder.AddFolder(Path.Combine(A, A1));
        folder.AddFile(Path.Combine(A, A1, TestFolder.NewName()), 300_000);
        folder.AddFolder(B);
        string inB = Path.GetFileName(folder.AddFile(Path.Combine(B, TestFolder.NewName()), 200_000));
        string file = Path.GetFileName(folder.AddFile(TestFolder.NewName(), 100_000));
        return (folder, file, inB);
    }

    /// <summary>Scans <paramref name="folder"/> and waits for the rings.</summary>
    public static AppSession ScanDrawn(TestFolder folder)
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
}
