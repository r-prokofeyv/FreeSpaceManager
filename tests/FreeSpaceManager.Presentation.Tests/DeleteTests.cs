using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Shell;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

using static FreeSpaceManager.Presentation.Tests.ResultsTestHelpers;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>Deletion to the Recycle Bin as in File Explorer and the model update (FR-ACT-06, FR-ACT-09, FR-MODEL-01, ADR-010, ADR-017).</summary>
[TestClass]
public sealed class DeleteTests
{
    private readonly FakeActions _fake = new();

    private async Task<ResultsViewModel> CreateAsync(FileTree? tree = null)
    {
        var r = new ResultsViewModel(Trees.Result(tree ?? Trees.Sample()), new DisplayContext(new FakeStrings()), null, _fake.Services);
        await r.ContentLoad;
        return r;
    }

    /// <summary>Root with files f1…f<paramref name="count"/>, file i of i×10 bytes.</summary>
    private static FileTree Flat(int count)
    {
        var tree = new FileTree(@"D:\Flat", NodeData.Directory());
        for (int i = 1; i <= count; i++)
        {
            tree.AddChild(tree.Root, $"f{i}", NodeData.File(i * 10, i * 10));
        }

        tree.Complete(attributeHardLinks: false);
        return tree;
    }

    private static DeleteResult Outcomes(IReadOnlyList<string> paths, params DeleteOutcome[] outcomes) =>
        new([.. paths.Select((p, i) => new DeleteItemResult(p, outcomes[i], []))]);

    [TestMethod]
    [TestProperty("Requirement", "NFR-SAFE-02")]
    public async Task DeletesOnlyOnCommand_SelectedPathsInListOrder()
    {
        var r = Select(await CreateAsync(), "z.txt", "small");
        Assert.IsEmpty(_fake.Shell.Deletes);

        await r.Actions.DeleteAsync();

        Assert.HasCount(1, _fake.Shell.Deletes);
        CollectionAssert.AreEqual(new[] { @"D:\Work\z.txt", @"D:\Work\small" }, _fake.Shell.Deletes[0].ToArray());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public async Task Recycled_ModelUpdated_MessageDoesNotPromiseFreeSpace()
    {
        var r = Select(await CreateAsync(), "z.txt", "small");

        await r.Actions.DeleteAsync();
        await r.ContentLoad;

        Assert.AreEqual(700, RootSize(r));
        CollectionAssert.AreEqual(new[] { "big", "empty" }, r.Content.Items.Select(i => i.Name).ToArray());
        Assert.AreEqual("Delete_RecycledFormat(300 B)", r.Actions.DeleteMessage);
        Assert.IsTrue(r.Actions.IsDeleteMessageOpen);
        Assert.IsTrue(r.Actions.CanOpenRecycleBin);
        CollectionAssert.AreEqual(new[] { r.Tree.Root }, r.Actions.Selection.ToArray());
        Assert.HasCount(1, _fake.Log.Deletes);
        Assert.AreEqual("Focus_FilesFormat(2)", r.FocusFilesText);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public async Task PartialResult_OnlyGoneObjectsLeaveModel()
    {
        _fake.Shell.DeleteHandler = p => Task.FromResult(Outcomes(p, DeleteOutcome.Recycled, DeleteOutcome.NotDeleted));
        var r = Select(await CreateAsync(), "z.txt", "small");

        await r.Actions.DeleteAsync();
        await r.ContentLoad;

        Assert.AreEqual(750, RootSize(r));
        CollectionAssert.AreEqual(new[] { "big", "small", "empty" }, r.Content.Items.Select(i => i.Name).ToArray());
        Assert.AreEqual("Delete_RecycledFormat(250 B) Delete_NotDeletedFormat(1)", r.Actions.DeleteMessage);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public async Task Destroyed_MessageNamesPermanentDeletion()
    {
        _fake.Shell.DeleteHandler = p => Task.FromResult(FakeShell.Uniform(p, DeleteOutcome.Destroyed));
        var r = Select(await CreateAsync(), "z.txt");

        await r.Actions.DeleteAsync();

        Assert.AreEqual(750, RootSize(r));
        Assert.AreEqual("Delete_DestroyedFormat(250 B)", r.Actions.DeleteMessage);
        Assert.IsFalse(r.Actions.CanOpenRecycleBin);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public async Task NothingGone_ModelUnchanged_NoMessage()
    {
        _fake.Shell.DeleteHandler = p => Task.FromResult(FakeShell.Uniform(p, DeleteOutcome.NotDeleted));
        var r = Select(await CreateAsync(), "z.txt", "big");
        long version = r.Tree.ModelVersion;

        await r.Actions.DeleteAsync();

        Assert.AreEqual(version, r.Tree.ModelVersion);
        Assert.IsFalse(r.Actions.IsDeleteMessageOpen);
        Assert.HasCount(2, r.Actions.Selection);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-LOG-01")]
    public async Task DeleteThrows_ExceptionLogged_ModelUnchanged()
    {
        var failure = new InvalidOperationException("boom");
        _fake.Shell.DeleteHandler = _ => Task.FromException<DeleteResult>(failure);
        var r = Select(await CreateAsync(), "z.txt");
        long version = r.Tree.ModelVersion;

        await r.Actions.DeleteAsync();

        var logged = Assert.ContainsSingle(_fake.Log.Failures);
        Assert.AreEqual((FileAction.Delete, "DeleteAsync", (Exception)failure), logged);
        Assert.AreEqual(version, r.Tree.ModelVersion);
        Assert.IsTrue(r.Actions.IsActionErrorOpen);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-LOG-01")]
    public async Task ConfirmationSettingUnreadable_ExceptionLogged_AppAsks()
    {
        var failure = new InvalidOperationException("boom");
        _fake.Shell.ConfirmsRecycleHandler = () => Task.FromException<bool>(failure);
        var r = Select(await CreateAsync(), "z.txt");

        await r.Actions.DeleteAsync();

        var logged = Assert.ContainsSingle(_fake.Log.Failures);
        Assert.AreEqual((FileAction.Delete, "ConfirmsRecycleAsync", (Exception)failure), logged);
        Assert.HasCount(1, _fake.Dialogs.Requests);
        Assert.IsEmpty(_fake.Shell.Deletes);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public async Task Missing_RemovedSilently()
    {
        _fake.Shell.DeleteHandler = p => Task.FromResult(FakeShell.Uniform(p, DeleteOutcome.Missing));
        var r = Select(await CreateAsync(), "z.txt");

        await r.Actions.DeleteAsync();

        Assert.AreEqual(750, RootSize(r));
        Assert.IsFalse(r.Actions.IsDeleteMessageOpen);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public async Task FocusDeleted_MovesToNearestAncestor()
    {
        var r = await CreateAsync();
        var big = Trees.Find(r.Tree, "big");
        var sub = Trees.Find(r.Tree, @"big\sub");
        r.NavigateTo(sub);
        await r.ContentLoad;
        CollectionAssert.AreEqual(new[] { sub }, r.Actions.Selection.ToArray());

        await r.Actions.DeleteAsync();
        await r.ContentLoad;

        Assert.IsFalse(r.Tree.IsValid(sub));
        Assert.AreEqual(big, r.Focus);
        Assert.AreEqual("big", r.Breadcrumbs[^1].Name);
        Assert.AreEqual(big, r.FolderTree.SelectedRow?.Id);
        Assert.IsFalse(r.FolderTree.Rows.Any(row => row.Id == sub));
        Assert.AreEqual(600, r.FolderTree.Rows.Single(row => row.Id == big).Size);
        CollectionAssert.AreEqual(new[] { "a.bin" }, r.Content.Items.Select(i => i.Name).ToArray());
        Assert.AreEqual("600 B", r.FocusSizeText);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public async Task FolderTree_ResortedAfterDeletion_ExpansionKept()
    {
        var r = await CreateAsync();
        var big = Trees.Find(r.Tree, "big");
        r.FolderTree.Expand(r.FolderTree.Rows.Single(row => row.Id == big));
        Select(r, "big");
        _fake.Shell.DeleteHandler = p => Task.FromResult(new DeleteResult([new DeleteItemResult(p[0], DeleteOutcome.NotDeleted, ["a.bin"])]));

        await r.Actions.DeleteAsync();

        // big 700 → 100: the order under the root is now big (100), small (50), empty.
        CollectionAssert.AreEqual(
            new[] { @"D:\Work", "big", "sub", "small", "empty" },
            r.FolderTree.Rows.Select(row => row.Name).ToArray());
        Assert.IsTrue(r.FolderTree.Rows[1].IsExpanded);
        Assert.AreEqual(400, RootSize(r));
        Assert.AreEqual(NodeTraits.None, r.Tree.GetInfo(big).Flags & NodeTraits.Incomplete);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public async Task PartialFolder_UnclearContents_MarkedIncomplete()
    {
        var r = Select(await CreateAsync(), "big", "small");
        _fake.Shell.DeleteHandler = p => Task.FromResult(new DeleteResult(
            [new DeleteItemResult(p[0], DeleteOutcome.NotDeleted, [@"sub\c.bin", @"SUB~1\x"]), new DeleteItemResult(p[1], DeleteOutcome.NotDeleted, [])],
            Unattributed: true));

        await r.Actions.DeleteAsync();

        var big = Trees.Find(r.Tree, "big");
        var small = Trees.Find(r.Tree, "small");
        Assert.AreEqual(600, r.Tree.GetInfo(big).Allocated);
        Assert.AreEqual(NodeTraits.Incomplete, r.Tree.GetInfo(big).Flags & NodeTraits.Incomplete);
        Assert.AreEqual(NodeTraits.Incomplete, r.Tree.GetInfo(small).Flags & NodeTraits.Incomplete);
        Assert.IsFalse(r.Actions.IsDeleteMessageOpen); // nothing requested went away
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public async Task ScanRoot_CannotBeDeleted_WithHint()
    {
        var r = await CreateAsync();

        Assert.IsFalse(r.Actions.DeleteCommand.CanExecute(null));
        Assert.AreEqual("Delete_RootHint", r.Actions.DeleteHint);
        await r.Actions.DeleteAsync();
        Assert.IsEmpty(_fake.Shell.Deletes);

        Select(r, "z.txt");
        Assert.IsTrue(r.Actions.DeleteCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, r.Actions.DeleteHint);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public async Task WhileDeleting_ActionsAndRescanBlocked()
    {
        var pending = new TaskCompletionSource<DeleteResult>();
        _fake.Shell.DeleteHandler = _ => pending.Task;
        var main = new MainViewModel(
            new ScanServices(new FakeScanner(), new FakeVolumeService(), new FakeCompactor(), new FakeLog()), new InlineDispatcher(), new FakeStrings(), new FakePicker(), _fake.Services);
        await main.ScanPathAsync(@"D:\Work");
        var r = main.Results!;
        await r.ContentLoad;
        Select(r, "z.txt");
        Assert.IsTrue(main.CanRescan);

        var running = r.Actions.DeleteAsync();

        Assert.IsTrue(r.Actions.IsDeleting);
        Assert.IsFalse(main.CanRescan);
        Assert.IsFalse(r.Actions.DeleteCommand.CanExecute(null));
        Assert.IsFalse(r.Actions.CopyPathCommand.CanExecute(null));
        Assert.IsFalse(r.Actions.OpenCommand.CanExecute(null));
        await main.GoHomeAsync();
        Assert.AreSame(r, main.Results); // the tree is not discarded under a running deletion

        pending.SetResult(FakeShell.Uniform([@"D:\Work\z.txt"], DeleteOutcome.Recycled));
        await running;

        Assert.IsFalse(r.Actions.IsDeleting);
        Assert.IsTrue(main.CanRescan);
        Assert.AreEqual(750, RootSize(r));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public async Task ShellFailure_ErrorShown_ModelUnchanged()
    {
        _fake.Shell.DeleteHandler = _ => Task.FromException<DeleteResult>(new InvalidOperationException("COM"));
        var r = Select(await CreateAsync(), "z.txt");
        long version = r.Tree.ModelVersion;

        await r.Actions.DeleteAsync();

        Assert.AreEqual(version, r.Tree.ModelVersion);
        Assert.IsTrue(r.Actions.IsActionErrorOpen);
        StringAssert.StartsWith(r.Actions.ActionErrorMessage, "Action_FailedFormat(Action_Delete|");
        Assert.AreEqual(FileAction.Delete, _fake.Log.Entries.Single().Action);
        Assert.IsFalse(r.Actions.IsDeleting);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public async Task OpenRecycleBin_CallsShell()
    {
        var r = await CreateAsync();

        await r.Actions.OpenRecycleBinAsync();

        Assert.AreEqual(1, _fake.Shell.RecycleBinOpened);
        Assert.AreEqual(FileAction.OpenRecycleBin, _fake.Log.Entries.Single().Action);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public async Task WindowsAsks_AppDoesNot()
    {
        var r = Select(await CreateAsync(), "z.txt");

        await r.Actions.DeleteAsync();

        Assert.IsEmpty(_fake.Dialogs.Requests);
        Assert.HasCount(1, _fake.Shell.Deletes);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public async Task WindowsDoesNotAsk_Cancel_NothingDeleted()
    {
        _fake.Shell.TurnWindowsConfirmationOff();
        var r = Select(await CreateAsync(), "z.txt");

        await r.Actions.DeleteAsync();

        var dialog = _fake.Dialogs.Requests.Single();
        Assert.AreEqual(DialogChoice.Close, dialog.DefaultChoice);
        StringAssert.StartsWith(dialog.Content, "DeleteConfirm_FileFormat(z.txt|250 B)");
        StringAssert.EndsWith(dialog.Content, @"D:\Work\z.txt");
        Assert.IsEmpty(_fake.Shell.Deletes);
        Assert.IsFalse(r.Actions.IsDeleting);
        Assert.HasCount(1, r.Actions.Selection);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public async Task WindowsDoesNotAsk_Confirmed_Deletes()
    {
        _fake.Shell.TurnWindowsConfirmationOff();
        _fake.Dialogs.Answer = DialogChoice.Primary;
        var r = Select(await CreateAsync(), "z.txt", "big");

        await r.Actions.DeleteAsync();

        var dialog = _fake.Dialogs.Requests.Single();
        StringAssert.StartsWith(dialog.Content, "DeleteConfirm_ManyFormat(2|");
        StringAssert.Contains(dialog.Content, @"D:\Work\big");
        Assert.HasCount(1, _fake.Shell.Deletes);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public async Task WindowsDoesNotAsk_Folder_DialogSaysWithContents()
    {
        _fake.Shell.TurnWindowsConfirmationOff();
        var r = Select(await CreateAsync(), "big");

        await r.Actions.DeleteAsync();

        StringAssert.StartsWith(_fake.Dialogs.Requests.Single().Content, "DeleteConfirm_FolderFormat(big|");
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    [DataRow(5, 150, false)]
    [DataRow(7, 280, true)]
    public async Task WindowsDoesNotAsk_Many_DialogShowsTotalAndFirstFivePaths(int count, int total, bool more)
    {
        _fake.Shell.TurnWindowsConfirmationOff();
        var r = Select(await CreateAsync(Flat(count)), [.. Enumerable.Range(1, count).Select(i => $"f{i}")]);

        await r.Actions.DeleteAsync();

        // Total of all selected, not the largest; at most five paths, then "and N more".
        string[] lines = _fake.Dialogs.Requests.Single().Content.Split(Environment.NewLine);
        Assert.AreEqual($"DeleteConfirm_ManyFormat({count}|{total} B)", lines[0]);
        Assert.AreEqual(2 + 5 + (more ? 1 : 0), lines.Length);
        Assert.IsTrue(lines.Skip(2).Take(5).All(l => l.StartsWith(@"D:\Flat\f", StringComparison.Ordinal)));
        if (more)
        {
            Assert.AreEqual($"DeleteConfirm_MoreFormat({count - 5})", lines[^1]);
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public async Task SelectionWithUnaccountedNode_CannotBeDeleted()
    {
        var tree = Trees.Sample();
        tree.SetUnaccounted(5000);
        var r = Select(await CreateAsync(tree), "z.txt", "Node_Unaccounted");

        // Every selected object must be actionable: one real file is not enough.
        Assert.IsFalse(r.Actions.DeleteCommand.CanExecute(null));
        await r.Actions.DeleteAsync();
        Assert.IsEmpty(_fake.Shell.Deletes);
        Assert.IsEmpty(_fake.Dialogs.Requests);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public async Task SettingUnreadable_AppAsks()
    {
        _fake.Shell.ConfirmsRecycleHandler = () => Task.FromException<bool>(new InvalidOperationException("COM"));
        var r = Select(await CreateAsync(), "z.txt");

        await r.Actions.DeleteAsync();

        Assert.HasCount(1, _fake.Dialogs.Requests);
        Assert.IsEmpty(_fake.Shell.Deletes);
    }
}
