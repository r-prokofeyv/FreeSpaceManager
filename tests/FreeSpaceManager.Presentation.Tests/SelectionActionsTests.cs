using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Shell;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

using A = FreeSpaceManager.Core.Model.FileAttributeBits;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>Actions on the selection: Open, In File Explorer, Copy path, Properties (FR-ACT-01..04, ADR-018).</summary>
[TestClass]
public sealed class SelectionActionsTests
{
    private readonly FakeActions _fake = new();

    private async Task<ResultsViewModel> CreateAsync(FileTree? tree = null)
    {
        var r = new ResultsViewModel(Trees.Result(tree ?? Trees.Sample()), new DisplayContext(new FakeStrings()), null, _fake.Services);
        await r.ContentLoad;
        return r;
    }

    private static ContentRowViewModel Row(ResultsViewModel r, string name) => r.Content.Items.Single(x => x.Name == name);

    private static async Task<ResultsViewModel> SelectAsync(ResultsViewModel r, params string[] names)
    {
        r.ActivatePane(ActivePane.Content);
        r.Content.SetSelectedRows(names.Select(n => Row(r, n)));
        await Task.CompletedTask;
        return r;
    }

    /// <summary>Root D:\Files with file <paramref name="name"/> having the given attributes.</summary>
    private static FileTree SingleFile(string name, uint attributes = A.Archive, long logical = 2048)
    {
        var tree = new FileTree(@"D:\Files", NodeData.Directory());
        tree.AddChild(tree.Root, name, NodeData.File(logical, 0) with { Attributes = attributes });
        tree.Complete(attributeHardLinks: false);
        return tree;
    }

    // ---------- Selection ----------

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    public async Task NothingSelectedInContent_ActsOnFocus()
    {
        var r = await CreateAsync();

        Assert.AreSequenceEqual([r.Tree.Root], r.Actions.Selection);
        Assert.AreEqual(@"D:\Work", r.Actions.Title);
        Assert.AreEqual("0.98 KB · Focus_FilesFormat(4)", r.Actions.Details);

        r.ActivatePane(ActivePane.Content);
        Assert.AreSequenceEqual([r.Tree.Root], r.Actions.Selection);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-03")]
    public async Task ContentSelection_InListOrder_CardShowsCountAndTotal()
    {
        var r = await SelectAsync(await CreateAsync(), "small", "big", "z.txt");

        Assert.AreSequenceEqual(
            [Trees.Find(r.Tree, "big"), Trees.Find(r.Tree, "z.txt"), Trees.Find(r.Tree, "small")],
            r.Actions.Selection);
        Assert.AreEqual("Selection_CountFormat(3)", r.Actions.Title);
        Assert.AreEqual("0.98 KB", r.Actions.Details);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public async Task SingleFileSelected_CardShowsFile()
    {
        var r = await SelectAsync(await CreateAsync(), "z.txt");

        Assert.AreEqual("z.txt", r.Actions.Title);
        Assert.AreEqual(NodeVisuals.FileGlyph, r.Actions.Glyph);
        Assert.AreEqual("250 B · 1/1/2024", r.Actions.Details);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    public async Task TreeActive_ContentSelectionIgnored()
    {
        var r = await SelectAsync(await CreateAsync(), "z.txt");

        r.ActivatePane(ActivePane.Tree);

        Assert.AreSequenceEqual([r.Tree.Root], r.Actions.Selection);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public async Task FocusChange_ClearsContentSelection()
    {
        var r = await SelectAsync(await CreateAsync(), "z.txt", "small");
        var big = Trees.Find(r.Tree, "big");

        r.NavigateTo(big);
        await r.ContentLoad;

        Assert.IsEmpty(r.Content.SelectedRows);
        Assert.AreSequenceEqual([big], r.Actions.Selection);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-03")]
    public async Task RowsFromPreviousList_Ignored()
    {
        var r = await CreateAsync();
        var stale = Row(r, "z.txt");
        await r.Content.SortByAsync(ContentSortColumn.Name);

        r.ActivatePane(ActivePane.Content);
        r.Content.SetSelectedRows([stale]);

        Assert.IsEmpty(r.Content.SelectedRows);
        Assert.AreSequenceEqual([r.Tree.Root], r.Actions.Selection);
    }

    // ---------- Open (FR-ACT-01, ADR-018) ----------

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public async Task OpenFile_PassedToWindows_WithoutDialog()
    {
        var r = await SelectAsync(await CreateAsync(), "z.txt");

        await r.Actions.OpenCommand.ExecuteAsync(null);

        Assert.AreSequenceEqual([@"D:\Work\z.txt"], _fake.Shell.Opened);
        Assert.IsEmpty(_fake.Dialogs.Requests);
        Assert.IsFalse(r.Actions.IsActionErrorOpen);
        Assert.AreEqual((FileAction.Open, 1, 0), (_fake.Log.Entries[0].Action, _fake.Log.Entries[0].Objects, _fake.Log.Entries[0].Error));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    [DataRow("setup.exe")]
    [DataRow("install.msi")]
    [DataRow("run.bat")]
    [DataRow("run.cmd")]
    [DataRow("script.ps1")]
    [DataRow("app.lnk")]
    [DataRow("site.url")]
    [DataRow("SETUP.EXE")]
    public async Task OpenProgram_LikeExplorer_NoOwnConfirmation(string name)
    {
        var r = await SelectAsync(await CreateAsync(SingleFile(name)), name);

        await r.Actions.OpenCommand.ExecuteAsync(null);

        Assert.AreSequenceEqual([@"D:\Files\" + name], _fake.Shell.Opened);
        Assert.IsEmpty(_fake.Dialogs.Requests, "Windows decides (ADR-018)");
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public async Task OpenFolder_PassedToWindows()
    {
        var r = await SelectAsync(await CreateAsync(), "big");

        await r.Actions.OpenCommand.ExecuteAsync(null);

        Assert.AreSequenceEqual([@"D:\Work\big"], _fake.Shell.Opened);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    [DataRow(A.Archive | A.RecallOnDataAccess)]
    [DataRow(A.Archive | A.RecallOnOpen)]
    [DataRow(A.Archive | A.Offline)]
    public async Task CloudFile_Warning_DefaultCancel_CancelDoesNotOpen(uint attributes)
    {
        var r = await SelectAsync(await CreateAsync(SingleFile("report.docx", attributes)), "report.docx");
        _fake.Dialogs.Answer = DialogChoice.Close;

        await r.Actions.OpenCommand.ExecuteAsync(null);

        Assert.HasCount(1, _fake.Dialogs.Requests);
        var request = _fake.Dialogs.Requests[0];
        Assert.AreEqual(DialogChoice.Close, request.DefaultChoice, "default is \"Cancel\"");
        Assert.AreEqual("OpenCloud_ContentFormat(report.docx|2.00 KB)", request.Content);
        Assert.IsEmpty(_fake.Shell.Opened);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public async Task CloudFile_Confirmed_Opens()
    {
        var r = await SelectAsync(await CreateAsync(SingleFile("report.docx", A.Archive | A.RecallOnDataAccess)), "report.docx");
        _fake.Dialogs.Answer = DialogChoice.Primary;

        await r.Actions.OpenCommand.ExecuteAsync(null);

        Assert.AreSequenceEqual([@"D:\Files\report.docx"], _fake.Shell.Opened);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public async Task LoadedCloudFile_NoWarning()
    {
        var r = await SelectAsync(await CreateAsync(SingleFile("report.docx", A.Archive | A.Pinned)), "report.docx");

        await r.Actions.OpenCommand.ExecuteAsync(null);

        Assert.IsEmpty(_fake.Dialogs.Requests);
        Assert.HasCount(1, _fake.Shell.Opened);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public async Task EnterOnFile_Opens_EnterOnFolder_Navigates()
    {
        var r = await CreateAsync();

        r.Content.Activate(Row(r, "z.txt"));
        await r.Content.LastActivation;
        r.Content.Activate(Row(r, "big"));

        Assert.AreSequenceEqual([@"D:\Work\z.txt"], _fake.Shell.Opened);
        Assert.AreEqual(Trees.Find(r.Tree, "big"), r.Focus);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public async Task OpenAndProperties_OnlyForOneObject()
    {
        var r = await SelectAsync(await CreateAsync(), "z.txt", "big");

        Assert.IsFalse(r.Actions.OpenCommand.CanExecute(null));
        Assert.IsFalse(r.Actions.PropertiesCommand.CanExecute(null));
        Assert.IsTrue(r.Actions.ShowInExplorerCommand.CanExecute(null));
        Assert.IsTrue(r.Actions.CopyPathCommand.CanExecute(null));
    }

    // ---------- Show in File Explorer (FR-ACT-02) ----------

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    public async Task Explorer_SameFolder_OneWindow()
    {
        var r = await SelectAsync(await CreateAsync(), "z.txt", "big");

        await r.Actions.ShowInExplorerCommand.ExecuteAsync(null);

        Assert.HasCount(1, _fake.Shell.Explorer);
        Assert.AreEqual(@"D:\Work", _fake.Shell.Explorer[0].Folder);
        Assert.AreSequenceEqual([@"D:\Work\big", @"D:\Work\z.txt"], _fake.Shell.Explorer[0].Items);
        Assert.IsEmpty(_fake.Dialogs.Requests);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    public async Task Explorer_Root_NoParentFolder()
    {
        var r = await CreateAsync(new FileTree(@"D:\", NodeData.Directory()).Completed());

        await r.Actions.ShowInExplorerCommand.ExecuteAsync(null);

        Assert.IsNull(_fake.Shell.Explorer.Single().Folder);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    [DataRow(1)]
    [DataRow(5)]
    public async Task Explorer_UpToFiveWindows_NoQuestion(int folders)
    {
        var actions = Standalone(out var tree);
        actions.SetSelection(FilesInFolders(tree, folders));

        await actions.ShowInExplorerCommand.ExecuteAsync(null);

        Assert.IsEmpty(_fake.Dialogs.Requests);
        Assert.HasCount(folders, _fake.Shell.Explorer);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    [DataRow(DialogChoice.Close, 0)]
    [DataRow(DialogChoice.Primary, 6)]
    public async Task Explorer_SixWindows_Question(DialogChoice answer, int expectedWindows)
    {
        var actions = Standalone(out var tree);
        actions.SetSelection(FilesInFolders(tree, 6));
        _fake.Dialogs.Answer = answer;

        await actions.ShowInExplorerCommand.ExecuteAsync(null);

        Assert.HasCount(1, _fake.Dialogs.Requests);
        Assert.AreEqual("Explorer_ManyContentFormat(6)", _fake.Dialogs.Requests[0].Content);
        Assert.HasCount(expectedWindows, _fake.Shell.Explorer);
    }

    // ---------- Copy path (FR-ACT-03) ----------

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-03")]
    public async Task CopyPath_OnePerLine_InListOrder()
    {
        var r = await SelectAsync(await CreateAsync(), "small", "z.txt");

        r.Actions.CopyPathCommand.Execute(null);

        Assert.AreEqual("D:\\Work\\z.txt\r\nD:\\Work\\small", _fake.Clipboard.Text);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-03")]
    public async Task CopyPath_Focus_IsRootPath()
    {
        var r = await CreateAsync();

        r.Actions.CopyPathCommand.Execute(null);

        Assert.AreEqual(@"D:\Work", _fake.Clipboard.Text);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-03")]
    public async Task CopyPath_ClipboardBusy_Message()
    {
        var r = await CreateAsync();
        _fake.Clipboard.Available = false;

        r.Actions.CopyPathCommand.Execute(null);

        Assert.IsTrue(r.Actions.IsActionErrorOpen);
        Assert.AreEqual("Action_CopyFailed", r.Actions.ActionErrorMessage);
    }

    // ---------- Properties (FR-ACT-04) ----------

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-04")]
    public async Task Properties_OneObject()
    {
        var r = await SelectAsync(await CreateAsync(), "big");

        await r.Actions.PropertiesCommand.ExecuteAsync(null);

        Assert.AreSequenceEqual([@"D:\Work\big"], _fake.Shell.Properties);
    }

    // ---------- Edge and error cases ----------

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public async Task UnaccountedNode_AllActionsUnavailable()
    {
        var tree = Trees.Sample();
        tree.SetUnaccounted(5000);
        var r = await CreateAsync(tree);
        await SelectAsync(r, "Node_Unaccounted");

        Assert.IsFalse(r.Actions.OpenCommand.CanExecute(null));
        Assert.IsFalse(r.Actions.ShowInExplorerCommand.CanExecute(null));
        Assert.IsFalse(r.Actions.CopyPathCommand.CanExecute(null));
        Assert.IsFalse(r.Actions.PropertiesCommand.CanExecute(null));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public async Task RemovedNode_NoAction()
    {
        var r = await SelectAsync(await CreateAsync(), "z.txt");

        r.Tree.RemoveSubtree(Trees.Find(r.Tree, "z.txt"));

        Assert.IsFalse(r.Actions.OpenCommand.CanExecute(null));
        await r.Actions.OpenAsync();
        await r.Actions.CopyPathAsync();
        Assert.IsEmpty(_fake.Shell.Opened);
        Assert.IsNull(_fake.Clipboard.Text);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public async Task Detached_NoSelection()
    {
        var r = await CreateAsync();

        r.Detach();

        Assert.IsEmpty(r.Actions.Selection);
        Assert.IsFalse(r.Actions.ShowInExplorerCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, r.Actions.Title);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public async Task ShellError_Message_ThenClearedOnSuccess()
    {
        var r = await SelectAsync(await CreateAsync(), "z.txt");
        _fake.Shell.Outcome = ShellOutcome.Failure(2);

        await r.Actions.OpenCommand.ExecuteAsync(null);

        Assert.IsTrue(r.Actions.IsActionErrorOpen);
        Assert.AreEqual("Action_FailedFormat(Action_Open|Win32_NotFound)", r.Actions.ActionErrorMessage);

        _fake.Shell.Outcome = ShellOutcome.Success;
        await r.Actions.PropertiesCommand.ExecuteAsync(null);
        Assert.IsFalse(r.Actions.IsActionErrorOpen);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public async Task UserCancelledWindowsDialog_NoMessage()
    {
        var r = await SelectAsync(await CreateAsync(), "z.txt");
        _fake.Shell.Outcome = ShellOutcome.Failure(ShellOutcome.ErrorCancelled);

        await r.Actions.OpenCommand.ExecuteAsync(null);

        Assert.IsFalse(r.Actions.IsActionErrorOpen);
    }

    private SelectionActionsViewModel Standalone(out FileTree tree)
    {
        var t = Trees.Wide(8);
        tree = t;
        return new SelectionActionsViewModel(() => t, new DisplayContext(new FakeStrings()), static (in NodeInfo i) => i.Allocated, _fake.Services, VolumeWatch.CreateNone(), static (_, _, _) => Task.FromResult(new DeletionSummary(0, 0, 0, 0, 0)));
    }

    /// <summary>One file from each of <paramref name="count"/> different folders of the <see cref="Trees.Wide"/> tree.</summary>
    private static List<NodeId> FilesInFolders(FileTree tree, int count)
    {
        var many = Trees.Find(tree, "many");
        var result = new List<NodeId>();
        foreach (var dir in tree.GetChildren(many))
        {
            if (result.Count == count)
            {
                break;
            }

            foreach (var file in tree.GetChildren(dir))
            {
                result.Add(file);
            }
        }

        return result;
    }
}

internal static class FileTreeTestExtensions
{
    public static FileTree Completed(this FileTree tree)
    {
        tree.Complete(attributeHardLinks: false);
        return tree;
    }
}

[TestClass]
public sealed class ContentSelectionRangesTests
{
    [TestMethod]
    [TestProperty("Requirement", "NFR-PERF-04")]
    public async Task Ranges_MapToRowsInListOrder_OutOfRangeIgnored()
    {
        var r = new ResultsViewModel(Trees.Result(Trees.Wide(1)), new DisplayContext(new FakeStrings()));
        await r.ContentLoad;
        r.NavigateTo(Trees.Find(r.Tree, "many"));
        await r.ContentLoad;
        r.ActivatePane(ActivePane.Content);

        r.Content.SetSelectedRanges([(0, 0), (-5, -1), (1, 99)]);

        Assert.HasCount(1, r.Content.SelectedRows);
        Assert.AreSame(r.Content.Items[0], r.Content.SelectedRows[0]);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-PERF-04")]
    public async Task SelectAll_30000Rows_Fast()
    {
        var r = new ResultsViewModel(Trees.Result(Trees.Wide(30_000)), new DisplayContext(new FakeStrings()));
        r.NavigateTo(Trees.Find(r.Tree, "many"));
        await r.ContentLoad;
        await r.ChartLoad; // the chart of 30,000 children is built in the background (I5.1): not part of the timed selection
        r.ActivatePane(ActivePane.Content);

        // Best of three: test assemblies run in parallel and a single run can be slowed by the others' CPU load.
        long best = long.MaxValue;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            r.Content.SetSelectedRanges([(5, 5)]);
            var watch = System.Diagnostics.Stopwatch.StartNew();

            r.Content.SetSelectedRanges([(0, 29_999)]);
            r.Content.SetSelectedRanges([(5, 5)]);
            r.Content.SetSelectedRanges([(0, 29_999)]);

            watch.Stop();
            best = Math.Min(best, watch.ElapsedMilliseconds);
        }

        Assert.HasCount(30_000, r.Actions.Selection);
        Assert.IsLessThan(150, best, $"{best} ms");
    }
}
