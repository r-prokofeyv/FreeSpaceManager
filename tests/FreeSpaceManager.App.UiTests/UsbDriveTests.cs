using System.Diagnostics;

namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// A scanned volume vanishes and comes back (<c>checklists/deletion.md</c> items 8, 9a–9e; NFR-REL-03, ARC-07). Automatically:
/// a <c>subst</c> drive letter over the test's own <c>%TEMP%\FsmCheck-&lt;GUID&gt;</c> is removed and defined again. Optionally,
/// on the removable drive the owner gave for tests (<c>FSM_USB_DRIVE</c>, e.g. <c>D:</c>; owner 2026-12-06): the tests work only
/// inside their own <c>&lt;drive&gt;\FsmCheck-&lt;GUID&gt;</c> and remove it.
/// </summary>
[TestClass]
public sealed class UsbDriveTests
{
    private static readonly TimeSpan VolumeBudget = TimeSpan.FromSeconds(5);

    /// <summary>Item 8: a removable drive has no Recycle Bin; Windows asks "Delete permanently?"; "No" keeps the file.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public void UsbDrive_NoRecycleBin_WindowsAsksPermanent_NoKeepsFile()
    {
        AppSession.RequireUiTests();
        using var folder = TestFolder.OnDrive(Drive());
        DeletionTests.AnswerNoToPermanentDeletion(folder, folder.LocalPath);
    }

    /// <summary>Items 9a–9e on a <c>subst</c> drive: removing the letter is what the app sees when a drive is ejected.</summary>
    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public void SubstDrive_Removed_ActionsDisabled_BackRescanWorks()
    {
        AppSession.RequireUiTests();
        using var folder = TestFolder.InTemp();
        using var subst = SubstDrive.Create(folder.LocalPath);
        string root = subst.Root + @"\";
        RunRemoval(
            root,
            path => File.WriteAllBytes(Path.Combine(root, path.Relative), new byte[path.Size]),
            sub => Directory.CreateDirectory(Path.Combine(root, sub)),
            remove: () => subst.Remove(),
            bringBack: () => subst.Define());
    }

    /// <summary>
    /// Items 9a–9e with a real "Safely remove" of the owner's drive; the owner plugs it in again after three beeps (5 min).
    /// Needs <c>FSM_USB_EJECT=1</c>: the drive stays stopped until it is replugged.
    /// </summary>
    [TestMethod]
    [TestCategory("Manual")]
    [TestProperty("Requirement", "NFR-REL-03")]
    public void UsbDrive_Removed_ActionsDisabled_ReinsertedRescanWorks()
    {
        AppSession.RequireUiTests();
        string drive = Drive();
        if (Environment.GetEnvironmentVariable("FSM_USB_EJECT") != "1")
        {
            Assert.Inconclusive("Ejects the drive; the owner must plug it in again for 9d: set FSM_USB_EJECT=1.");
        }

        using var folder = TestFolder.OnDrive(drive);
        RunRemoval(
            folder.LocalPath,
            file => folder.AddFile(file.Relative, file.Size),
            sub => folder.AddFolder(sub),
            remove: () => WindowsShell.Eject(drive, TimeSpan.FromSeconds(30)),
            bringBack: () =>
            {
                for (int i = 0; i < 3; i++)
                {
                    Console.Beep(880, 300);
#pragma warning disable S2925 // A manual test: the pause between beeps tells the owner to plug the drive back in.
                    Thread.Sleep(200);
#pragma warning restore S2925
                }

                try
                {
                    AppSession.WaitFor(() => Directory.Exists(folder.LocalPath) ? folder : null, "the drive plugged in again", TimeSpan.FromMinutes(5));
                    return true;
                }
                catch (TimeoutException)
                {
                    return false;
                }
            });
    }

    /// <summary>
    /// Three windows on the same folder: A active, B minimized, C in the background with a file selected. After the volume is
    /// gone: A shows "Volume unavailable" within 5 s and blocks every action (9a); Del in C as soon as it comes to the front
    /// does nothing (9c); F5 in A — the start screen with an error (9e); B shows the message at once when restored (9b).
    /// When the volume is back, B keeps the message until F5, then the actions work (9d). Whatever fails while the volume is
    /// out is recorded and the run goes on, so that one removal checks everything.
    /// </summary>
    private static void RunRemoval(
        string scanPath, Action<(string Relative, int Size)> addFile, Action<string> addFolder, Func<bool> remove, Func<bool> bringBack)
    {
        var problems = new List<string>();
        void Check(bool ok, string item)
        {
            if (!ok)
            {
                problems.Add(item);
            }
        }

        string file = TestFolder.NewName();
        string sub = TestFolder.NewName(string.Empty);
        addFile((file, 100_000));
        addFolder(sub);
        addFile((Path.Combine(sub, TestFolder.NewName()), 50_000));

        using var appB = AppSession.Scan(scanPath);
        appB.Minimize();
        using var appC = AppSession.Scan(scanPath);
        appC.Click(file);
        string filesBefore = appC.FocusFiles;
        using var appA = AppSession.Scan(scanPath);
        appA.Click(file);

        appA.BringToTop();
        var watch = Stopwatch.StartNew();
        if (!remove())
        {
            Assert.Fail("The volume did not go away: something holds it (the app's windows are open on it).");
        }

        try
        {
            CheckRemoved(appA, appB, appC, file, sub, filesBefore, watch, Check);
        }
        catch (Exception ex) when (ex is TimeoutException or System.Windows.Automation.ElementNotAvailableException
            or System.Windows.Automation.ElementNotEnabledException or AssertFailedException)
        {
            Check(false, "stopped while the volume was out: " + ex.Message);
        }

        if (!bringBack())
        {
            Assert.Inconclusive("9d not checked: the volume did not come back. Found: " + string.Join("; ", problems));
        }

        Thread.Sleep(TimeSpan.FromSeconds(6)); // longer than the poll interval: the window must not "recover" by itself
        appB.BringToTop();
        Check(appB.IsShown("VolumeUnavailableBar"), "9d: the message must stay after the volume is back");
        Check(!appB.IsEnabled("CommandOpen"), "9d: actions must stay disabled until a new scan");
        appB.Press(Mouse.F5);
        appB.WaitHidden("VolumeUnavailableBar");
        appB.Click(file);
        Check(appB.IsEnabled("CommandDelete"), "9d: after F5 the actions must work again");

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    /// <summary>9a, 9c, 9e, 9b while the volume is out.</summary>
    private static void CheckRemoved(
        AppSession appA, AppSession appB, AppSession appC, string file, string sub, string filesBefore, Stopwatch watch, Action<bool, string> check)
    {
        // 9a: the active window notices within 5 s; every action is disabled; browsing works. Nothing touches the other
        // windows before: activating one of them would deactivate A, and an inactive window does not poll (ARC-07).
        bool activeAtRemoval = appA.IsForeground;
        try
        {
            appA.WaitShown("VolumeUnavailableBar", VolumeBudget + TimeSpan.FromSeconds(3));
        }
        catch (TimeoutException)
        {
            check(false, $"9a: no message within 8 s (A was the active window at the removal: {activeAtRemoval}, now: {appA.IsForeground})");
        }

        check(watch.Elapsed <= VolumeBudget + TimeSpan.FromSeconds(1), $"9a: the message took {watch.Elapsed.TotalSeconds:F1} s (budget 5 s)");
        foreach (string button in AppSession.CommandButtons)
        {
            check(!appA.IsEnabled(button), $"9a: card button {button} must be disabled");
        }

        appA.Press(Mouse.Delete);
        check(!appA.IsDialogOpen, "9a: Del must do nothing");
        appA.Press(Mouse.Enter);
        appA.DoubleClick(file);
        check(!appA.IsShown("ActionErrorBar"), "9a: Enter and double click must do nothing (no action error)");
        appA.RightClick(file);
        foreach (var (item, enabled) in appA.MenuItemsEnabled(AppSession.ContentMenuItems))
        {
            check(!enabled, $"9a: menu item {item} must be disabled");
        }

        appA.CloseMenu();
        appA.Click(sub, AppSession.FolderTree);
        check(appA.FocusName == sub, "9a: the tree must stay browsable");
        appA.SelectTab("LargeFilesTab");
        check(appA.RowTexts(AppSession.LargeFilesList).Count == 1, "9a: \"Large files\" of the subfolder (one file) must stay browsable");

        // 9c: Del in C as soon as it comes to the front: activation probes the volume at once, and the probe before the
        // action stops it if it comes first; either way nothing is deleted and nothing is asked.
        appC.Press(Mouse.Delete);
        check(!appC.IsDialogOpen, "9c: Del on a removed volume must not ask anything");
        check(appC.IsShown("VolumeUnavailableBar"), "9c: Del on a removed volume must show \"Volume unavailable\"");
        check(appC.FocusFiles == filesBefore, "9c: the numbers must not change");
        if (appC.IsDialogOpen)
        {
            appC.CancelDialog();
        }

        // 9e: F5 without the volume — the start screen with the error.
        appA.Press(Mouse.F5);
        AppSession.WaitFor(() => appA.IsStartScreen ? appA : null, "9e: start screen after F5");
        check(appA.IsShown("StartErrorBar"), "9e: the start screen must show the error");

        // 9b: a minimized window shows the message as soon as it is restored.
        var restore = Stopwatch.StartNew();
        appB.Restore();
        appB.WaitShown("VolumeUnavailableBar", TimeSpan.FromSeconds(5));
        check(restore.Elapsed <= TimeSpan.FromSeconds(2), $"9b: the message took {restore.Elapsed.TotalSeconds:F1} s after restoring");
    }

    /// <summary>The drive the owner allowed for tests, e.g. <c>D:</c>; it must be removable and present.</summary>
    private static string Drive()
    {
        string? drive = Environment.GetEnvironmentVariable("FSM_USB_DRIVE");
        if (string.IsNullOrEmpty(drive))
        {
            Assert.Inconclusive("Set FSM_USB_DRIVE to the drive the owner gave for tests, e.g. D:.");
        }

        var info = new DriveInfo(drive);
        if (!info.IsReady || info.DriveType != DriveType.Removable)
        {
            Assert.Inconclusive($"{drive} is not a removable drive that is ready.");
        }

        return drive;
    }
}
