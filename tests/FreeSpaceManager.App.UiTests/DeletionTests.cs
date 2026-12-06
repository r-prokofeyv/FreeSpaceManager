namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// Deletion as in File Explorer (FR-ACT-06, FR-ACT-09, ADR-017, ADR-019): <c>checklists/deletion.md</c> items 1, 3–7.
/// Everything lives in <c>%TEMP%\FsmCheck-&lt;GUID&gt;</c>; objects are named <c>Fsm-&lt;GUID&gt;</c>, and only those reach the
/// Recycle Bin (items 1, 3, 5, 6). Windows windows are answered by the AutomationIds of their buttons (their names follow the
/// Windows language); a missing button fails with a dump of the windows.
/// </summary>
[TestClass]
public sealed class DeletionTests
{
    private static readonly TimeSpan WindowsWait = TimeSpan.FromSeconds(30);

    /// <summary>"Skip" of the "File In Use" window (class OperationStatusWindow).</summary>
    private const string SkipButton = "eltInterruptSkipBtn";

    /// <summary>"No" of the "Delete permanently?" message box: IDNO.</summary>
    private const string NoButton = "2";

    /// <summary>"Cancel" of the progress window (class OperationStatusWindow).</summary>
    private static readonly string[] CancelProgressButtons = ["eltCancelBtn", "eltCancelButton", "eltStopBtn", "eltStopButton"];

    /// <summary>Item 1: a file and a folder go to the Recycle Bin; the numbers drop without a rescan; the message offers the Recycle Bin.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    [TestProperty("Requirement", "FR-ACT-09")]
    public void FileAndFolder_GoToRecycleBin_NumbersDrop()
    {
        AppSession.RequireUiTests();
        using var folder = TestFolder.InTemp();
        string file = folder.AddFile(TestFolder.NewName(), 300_000);
        string sub = folder.AddFolder(TestFolder.NewName(string.Empty));
        folder.AddFile(Path.Combine(sub, TestFolder.NewName()), 100_000);
        string kept = folder.AddFile(TestFolder.NewName(), 50_000);
        using var app = AppSession.Scan(folder.LocalPath);
        string sizeBefore = app.FocusSize;
        string filesBefore = app.FocusFiles;

        app.Click(file);
        app.ControlClick(sub);
        app.DeleteSelection();

        app.WaitShown("DeleteMessageBar", WindowsWait);
        Assert.IsTrue(app.IsShown("OpenRecycleBinButton"), "the message must offer to open the Recycle Bin");
        Assert.IsFalse(folder.FileExists(file));
        Assert.IsFalse(folder.FolderExists(sub));
        Assert.IsTrue(WindowsShell.RecycleBinContains(file), "the file is not in the Recycle Bin");
        Assert.IsTrue(WindowsShell.RecycleBinContains(sub), "the folder is not in the Recycle Bin");
        app.WaitRowGone(AppSession.ContentList, file);
        app.WaitRowGone(AppSession.ContentList, sub);
        Assert.IsTrue(app.HasRow(AppSession.ContentList, kept));
        Assert.AreNotEqual(sizeBefore, app.FocusSize, "the size must drop without a rescan");
        Assert.AreNotEqual(filesBefore, app.FocusFiles, "the file count must drop without a rescan");
        Assert.AreEqual(SizeOf(app, kept), app.FocusSize, "only the kept file is left");
    }

    /// <summary>Item 3: Windows reports "File In Use"; "Skip" deletes the other file, the locked one stays with correct numbers.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    [TestProperty("Requirement", "FR-ACT-09")]
    public void LockedFile_Skip_DeletesOtherKeepsLocked()
    {
        AppSession.RequireUiTests();
        using var folder = TestFolder.InTemp();
        string locked = folder.AddFile(TestFolder.NewName(), 200_000);
        string other = folder.AddFile(TestFolder.NewName(), 100_000);
        using var app = AppSession.Scan(folder.LocalPath);
        folder.Lock(locked);

        app.Click(locked);
        app.ControlClick(other);
        app.DeleteSelection();
        AppSession.PressButton(app.WaitWindowsButton(WindowsWait, SkipButton));

        app.WaitRowGone(AppSession.ContentList, other);
        folder.ReleaseLocks();
        Assert.IsFalse(folder.FileExists(other), "the other file must be deleted");
        Assert.IsTrue(folder.FileExists(locked), "the locked file must stay");
        Assert.IsTrue(app.HasRow(AppSession.ContentList, locked), "the locked file must stay in the list");
        Assert.AreEqual(SizeOf(app, locked), app.FocusSize, "the numbers must count only the locked file");
    }

    /// <summary>Item 4: a path without a Recycle Bin (UNC); Windows asks "Delete permanently?"; "No" keeps the file.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public void NoRecycleBin_WindowsAsksPermanent_NoKeepsFile()
    {
        AppSession.RequireUiTests();
        using var folder = TestFolder.InTemp();
        if (!Directory.Exists(folder.UncPath))
        {
            Assert.Inconclusive("The administrative share is not reachable: " + folder.UncPath);
        }

        AnswerNoToPermanentDeletion(folder, folder.UncPath);
    }

    /// <summary>Item 5: the current folder is deleted from the tree; the focus moves to the nearest existing ancestor.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public void CurrentFolderDeleted_FocusMovesToParent()
    {
        AppSession.RequireUiTests();
        using var folder = TestFolder.InTemp();
        string sub = folder.AddFolder(TestFolder.NewName(string.Empty));
        folder.AddFile(Path.Combine(sub, TestFolder.NewName()), 100_000);
        folder.AddFile(TestFolder.NewName(), 50_000);
        using var app = AppSession.Scan(folder.LocalPath);
        string root = app.FocusName;

        app.Click(sub, AppSession.FolderTree);
        Assert.AreEqual(sub, app.FocusName, "precondition: the folder is the current one");
        app.DeleteSelection();

        AppSession.WaitFor(() => app.FocusName == root ? root : null, "focus back on the scan root");
        Assert.IsFalse(folder.FolderExists(sub));
        app.WaitRowGone(AppSession.FolderTree, sub);
    }

    /// <summary>Item 6: "Cancel" in the Windows progress window; the numbers match what actually went.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public void CancelInProgress_NumbersMatchDisk()
    {
        AppSession.RequireUiTests();
        const int Count = 1500;
        using var folder = TestFolder.InTemp();
        for (int i = 0; i < Count; i++)
        {
            folder.AddFile(TestFolder.NewName(), 4096);
        }

        using var app = AppSession.Scan(folder.LocalPath);
        Assert.AreEqual(Count, Number(app.FocusFiles), "precondition: all files counted");

        app.Click(FirstRow(app, AppSession.ContentList));
        app.SelectAll();
        app.DeleteSelection();
        try
        {
            AppSession.PressButton(app.WaitWindowsButton(WindowsWait, CancelProgressButtons));
        }
        catch (TimeoutException) when (folder.CountFiles() == 0)
        {
            Assert.Inconclusive("Windows finished before its progress window appeared: more files are needed.");
        }

        app.WaitShown("DeleteMessageBar", WindowsWait);
        int left = folder.CountFiles();
        Assert.IsTrue(left is > 0 and < Count, $"the cancel came too late or too early: {left} of {Count} left");
        Assert.AreEqual(left, Number(app.FocusFiles), "the file count must match the disk");
    }

    /// <summary>Item 7: the scan root is selected; "Delete" is disabled with the hint "analyze its parent folder"; Del does nothing.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public void ScanRootSelected_DeleteDisabledWithHint()
    {
        AppSession.RequireUiTests();
        using var folder = TestFolder.InTemp();
        folder.AddFile(TestFolder.NewName(), 50_000);
        using var app = AppSession.Scan(folder.LocalPath);

        app.Click(FirstRow(app, AppSession.FolderTree), AppSession.FolderTree);

        Assert.IsFalse(app.IsEnabled("CardDelete"), "Delete must be disabled for the scan root");
        Assert.AreNotEqual(string.Empty, app.HelpText("CardDelete"), "the hint must explain why");
        app.Press(Mouse.Delete);
        Assert.IsFalse(app.IsDialogOpen, "Del must not ask to delete the scan root");
        Assert.IsTrue(Directory.Exists(folder.LocalPath));
    }

    /// <summary>Items 4 and 8: Windows asks before a permanent deletion; "No" keeps the file and shows no message.</summary>
    internal static void AnswerNoToPermanentDeletion(TestFolder folder, string scanPath)
    {
        string file = folder.AddFile(TestFolder.NewName(), 100_000);
        using var app = AppSession.Scan(scanPath);

        app.Click(file);
        app.DeleteSelection();
        AppSession.PressButton(app.WaitWindowsButton(WindowsWait, NoButton));

        AppSession.Settle();
        Assert.IsTrue(folder.FileExists(file), "\"No\" must keep the file");
        Assert.IsTrue(app.HasRow(AppSession.ContentList, file));
        Assert.IsFalse(app.IsShown("DeleteMessageBar"), "nothing was deleted: no message");
    }

    /// <summary>Size text of a "Contents" row: its accessible name is "name, size, percent".</summary>
    internal static string SizeOf(AppSession app, string name) => app.RowText(AppSession.ContentList, name).Split(", ")[1];

    /// <summary>Name of the top row: accessible names are "name, …".</summary>
    internal static string FirstRow(AppSession app, string list) => app.RowNames(list)[0].Split(", ")[0];

    /// <summary>The number in a text such as "1 234 files", whatever the group separator.</summary>
    internal static int Number(string text) => int.Parse(new string([.. text.Where(char.IsAsciiDigit)]), System.Globalization.CultureInfo.InvariantCulture);
}
