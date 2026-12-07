using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>Commands and states that the View binds through behaviors (keyboard, breadcrumbs, drop, notifications).</summary>
[TestClass]
public sealed class InteractionTests
{
    private static ResultsViewModel Results() =>
        new(Trees.Result(Trees.Sample()), new DisplayContext(new FakeStrings()));

    private static (MainViewModel Vm, FakeScanner Scanner) CreateMain()
    {
        var scanner = new FakeScanner();
        return (new MainViewModel(new ScanServices(scanner, new FakeVolumeService(), new FakeCompactor(), new FakeLog()), new InlineDispatcher(), new FakeStrings(), new FakePicker(), new FakeActions().Services), scanner);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-05")]
    public void Tree_RightExpands_LeftCollapsesThenGoesToParent()
    {
        var r = Results();
        var tree = r.FolderTree;
        tree.SelectedRow = tree.Rows[1]; // big
        tree.ExpandSelectedCommand.Execute(null);
        Assert.IsTrue(tree.Rows[1].IsExpanded);

        tree.SelectedRow = tree.Rows[2]; // sub
        Assert.AreEqual("sub", r.FocusName);
        tree.CollapseSelectedCommand.Execute(null); // not expanded → to the parent
        Assert.AreSame(tree.Rows[1], tree.SelectedRow);
        Assert.AreEqual("big", r.FocusName);

        tree.CollapseSelectedCommand.Execute(null); // expanded → collapse
        Assert.IsFalse(tree.Rows[1].IsExpanded);

        tree.SelectedRow = tree.Rows[0];
        tree.CollapseSelectedCommand.Execute(null); // the root collapses
        tree.CollapseSelectedCommand.Execute(null); // the root has no parent
        Assert.HasCount(1, tree.Rows);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-05")]
    public void Tree_CommandsWithoutSelection_DoNothing()
    {
        var r = Results();
        r.FolderTree.SelectedRow = null;
        r.FolderTree.ExpandSelectedCommand.Execute(null);
        r.FolderTree.CollapseSelectedCommand.Execute(null);
        Assert.HasCount(4, r.FolderTree.Rows);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-05")]
    public void BreadcrumbCommand_NavigatesByIndex()
    {
        var r = Results();
        r.NavigateTo(Trees.Find(r.Tree, @"big\sub"));
        r.NavigateToBreadcrumbCommand.Execute(1);
        Assert.AreEqual(Trees.Find(r.Tree, "big"), r.Focus);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-01")]
    public void FocusSummary_NameSizeFiles()
    {
        var r = Results();
        Assert.AreEqual(@"D:\Work", r.FocusName);
        Assert.AreEqual("0.98 KB", r.FocusSizeText);
        Assert.AreEqual("Focus_FilesFormat(4)", r.FocusFilesText);
        r.NavigateTo(Trees.Find(r.Tree, "small"));
        Assert.AreEqual("small", r.FocusName);
        Assert.AreEqual("50 B", r.FocusSizeText);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-01")]
    public async Task ContentActivateCommand_EnterOnFolder()
    {
        var r = Results();
        await r.ContentLoad;
        r.Content.SelectedItem = r.Content.Items[0];
        r.Content.ActivateSelectedCommand.Execute(null);
        Assert.AreEqual(Trees.Find(r.Tree, "big"), r.Focus);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    public async Task Drop_Folder_Scans_NonFolder_ShowsNotice()
    {
        var (vm, scanner) = CreateMain();
        using (vm)
        {
            await vm.ScanDroppedAsync(null);
            Assert.IsTrue(vm.HasNotice);
            Assert.AreEqual("Drop_NotFolder", vm.Notice);
            vm.HasNotice = false;
            Assert.AreEqual(string.Empty, vm.Notice);
            vm.HasNotice = true; // cannot open without text
            Assert.IsFalse(vm.HasNotice);

            await vm.ScanDroppedAsync(@"E:\Dropped");
            Assert.AreEqual(@"E:\Dropped", scanner.Targets.Single());
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-03")]
    public void ShowNotice_ForCorruptSettings()
    {
        var (vm, _) = CreateMain();
        using (vm)
        {
            vm.ShowNotice("Settings_CorruptReset");
            Assert.IsTrue(vm.HasNotice);
            vm.ShowNotice(null!);
            Assert.IsFalse(vm.HasNotice);
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-01")]
    public void VolumeGlyph_ByDriveKind()
    {
        var s = new FakeStrings();
        var display = new DisplayContext(s);
        Assert.AreEqual("\uE8CE", new VolumeItemViewModel(@"Z:\", Core.Volumes.DriveKind.Network, display, _ => Task.CompletedTask).Glyph);
        Assert.AreEqual("\uE88E", new VolumeItemViewModel(@"E:\", Core.Volumes.DriveKind.Removable, display, _ => Task.CompletedTask).Glyph);
        Assert.AreEqual("\uEDA2", new VolumeItemViewModel(@"C:\", Core.Volumes.DriveKind.Fixed, display, _ => Task.CompletedTask).Glyph);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-01")]
    public async Task StartSubmitCommand_ScansPathText()
    {
        var (vm, scanner) = CreateMain();
        using (vm)
        {
            vm.Start.PathText = @"D:\Typed";
            await vm.Start.SubmitPathCommand.ExecuteAsync(null);
            Assert.AreEqual(@"D:\Typed", scanner.Targets.Single());
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-PERF-02")]
    public async Task Detach_ReleasesRowsAndCollections_RowsNoLongerReachModel()
    {
        var r = Results();
        await r.ContentLoad;
        var big = r.FolderTree.Rows[1];
        int focusEvents = 0;
        r.PropertyChanged += (_, e) => focusEvents += e.PropertyName == nameof(ResultsViewModel.Focus) ? 1 : 0;

        var original = r.Tree;
        r.Detach();

        Assert.AreNotSame(original, r.Tree, "the scan tree is released even if the view model is still referenced");
        Assert.AreSame(ResultsViewModel.DetachedTree, r.Tree);
        r.NavigateTo(Trees.Find(original, "big")); // nodes of the old tree are no longer valid
        r.GoUp();
        await r.Content.LoadAsync(r.Tree.Root);
        Assert.IsEmpty(r.Content.Items);
        Assert.IsEmpty(r.FolderTree.Rows);
        Assert.IsNull(r.FolderTree.SelectedRow);
        Assert.IsEmpty(r.Content.Items);
        Assert.IsEmpty(r.Breadcrumbs);
        big.Toggle(); // a row held by XAML no longer reaches the model
        Assert.IsFalse(big.IsExpanded);
        Assert.AreEqual(0, focusEvents);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-PERF-02")]
    public async Task Rescan_DetachesPreviousResults()
    {
        var (vm, _) = CreateMain();
        using (vm)
        {
            await vm.ScanPathAsync(@"D:\Work");
            var first = vm.Results!;
            var row = first.FolderTree.Rows[1];
            await vm.RescanAsync();
            Assert.IsEmpty(first.FolderTree.Rows);
            row.Toggle();
            Assert.IsFalse(row.IsExpanded);

            var second = vm.Results!;
            vm.GoHome();
            Assert.IsNotEmpty(second.FolderTree.Rows); // "Disks" keeps the result (UX-02)

            await vm.ScanPathAsync(@"D:\Work");
            Assert.IsEmpty(second.FolderTree.Rows);
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-A11Y-01")]
    public async Task Rows_ToString_IsAccessibleName()
    {
        var r = Results();
        await r.ContentLoad;
        Assert.AreEqual("big, 700 B", r.FolderTree.Rows[1].ToString());
        Assert.AreEqual("big, 700 B, 70.0%", r.Content.Items[0].ToString());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public void NodeIdsOnly_RowsExposeIds()
    {
        var r = Results();
        Assert.IsTrue(r.FolderTree.Rows.All(row => r.Tree.IsValid(row.Id)));
        Assert.AreEqual(r.Tree.Root, r.FolderTree.Rows[0].Id);
        Assert.IsInstanceOfType<NodeId>(r.Breadcrumbs[0].Id);
    }
}
