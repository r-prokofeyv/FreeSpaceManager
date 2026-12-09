using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Shell;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>"Files" tab (FR-LIST-02, UX-07): background build, focus changes, sorting, filter, selection, actions.</summary>
[TestClass]
public sealed class LargeFilesTests
{
    private readonly FakeActions _fake = new();

    /// <summary>Sample tree, "Files" tab shown and built.</summary>
    private async Task<ResultsViewModel> CreateAsync(FileTree? tree = null)
    {
        var r = new ResultsViewModel(Trees.Result(tree ?? Trees.Sample()), new DisplayContext(new FakeStrings()), null, _fake.Services, categories: FakeTypeHint.Classifier);
        await r.ContentLoad;
        r.IsLargeFilesTab = true;
        await r.LargeFilesLoad;
        return r;
    }

    private static string[] Names(ResultsViewModel r) => [.. r.LargeFiles.Items.Select(i => i.Name)];

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public async Task Shown_AllLevelsLargestFirst_WithFolderTypeAndSummary()
    {
        var r = await CreateAsync();

        Assert.AreSequenceEqual(["a.bin", "z.txt", "c.bin", "b.bin"], Names(r));
        var c = r.LargeFiles.Items[2];
        Assert.AreEqual(@"big\sub", c.Path);
        Assert.AreEqual("Category_Other", c.Type);
        Assert.AreEqual("100 B", c.SizeText);
        Assert.AreEqual(2, c.Index);
        Assert.AreEqual(string.Empty, r.LargeFiles.Items[1].Path);
        Assert.AreEqual(@"c.bin, 100 B, big\sub", c.ToString());
        Assert.AreEqual("LargeFiles_SummaryFormat(4|4|Work)", r.LargeFiles.SummaryText);
        Assert.IsFalse(r.LargeFiles.IsLoading);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public async Task Hidden_NothingComputed_UntilShown_ThenCurrentFocus()
    {
        var r = new ResultsViewModel(Trees.Result(Trees.Sample()), new DisplayContext(new FakeStrings()), null, _fake.Services, categories: FakeTypeHint.Classifier);
        await r.ContentLoad;
        r.NavigateTo(Trees.Find(r.Tree, "big"));
        await r.LargeFilesLoad;
        Assert.IsEmpty(r.LargeFiles.Items);

        r.IsLargeFilesTab = true;
        await r.LargeFilesLoad;

        Assert.AreSequenceEqual(["a.bin", "c.bin"], Names(r));
        Assert.AreEqual("sub", r.LargeFiles.Items[1].Path);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public async Task FocusChangedDuringBuild_OnlyLatestFocusShown()
    {
        var r = await CreateAsync();

        r.NavigateTo(Trees.Find(r.Tree, "big"));
        var first = r.LargeFilesLoad;
        r.NavigateTo(Trees.Find(r.Tree, "small"));
        await first;
        await r.LargeFilesLoad;

        Assert.AreSequenceEqual(["b.bin"], Names(r));
        Assert.AreEqual(Trees.Find(r.Tree, "small"), r.LargeFiles.Focus);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public async Task LargeTree_KeepsOnlyMaxFiles()
    {
        var tree = new FileTree(@"C:\Many", NodeData.Directory());
        var dir = tree.AddChild(tree.Root, "d", NodeData.Directory());
        for (int i = 0; i < LargeFilesViewModel.MaxFiles + 500; i++)
        {
            tree.AddChild(dir, $"f{i:D5}.dat", NodeData.File(i + 1, i + 1));
        }

        tree.Complete(attributeHardLinks: false);
        var r = await CreateAsync(tree);

        Assert.HasCount(LargeFilesViewModel.MaxFiles, r.LargeFiles.Items);
        Assert.AreEqual("f01499.dat", r.LargeFiles.Items[0].Name);
        Assert.AreEqual("f00500.dat", r.LargeFiles.Items[^1].Name);
        Assert.AreEqual("LargeFiles_SummaryFormat(1,000|1,500|Many)", r.LargeFiles.SummaryText);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public async Task SortMenu_DefaultDirections_SameAgainFlips()
    {
        var r = await CreateAsync();
        var list = r.LargeFiles;
        Assert.AreEqual("Content_SortBySize", list.SortText);

        list.SortByNameCommand.Execute(null);
        Assert.AreSequenceEqual(["a.bin", "b.bin", "c.bin", "z.txt"], Names(r));
        Assert.IsFalse(list.SortDescending);
        Assert.AreEqual("Content_SortByName", list.SortText);
        Assert.AreNotEqual(string.Empty, list.NameSortGlyph);
        Assert.AreEqual(string.Empty, list.SizeSortGlyph);

        list.SortByNameCommand.Execute(null);
        Assert.AreSequenceEqual(["z.txt", "c.bin", "b.bin", "a.bin"], Names(r));

        list.SortByModifiedCommand.Execute(null);
        Assert.IsTrue(list.SortDescending);
        Assert.AreEqual("Content_SortByModified", list.SortText);
        Assert.AreSequenceEqual(["c.bin", "a.bin", "b.bin", "z.txt"], Names(r));

        list.SortBySizeCommand.Execute(null);
        Assert.AreSequenceEqual(["a.bin", "z.txt", "c.bin", "b.bin"], Names(r));
        list.SortBySizeCommand.Execute(null);
        Assert.AreSequenceEqual(["b.bin", "c.bin", "z.txt", "a.bin"], Names(r));
        Assert.AreSequenceEqual([0, 1, 2, 3], r.LargeFiles.Items.Select(i => i.Index));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public async Task SizePresets_AnySizeByDefault_ChosenOneMarked_OwnValueApart()
    {
        var r = await CreateAsync();
        var list = r.LargeFiles;

        Assert.AreSequenceEqual([0d, 10, 100, 500, 1024], list.SizePresets.Select(p => p.Megabytes));
        Assert.AreEqual("LargeFiles_AnySize", list.SizeChipText);
        Assert.IsTrue(list.SizePresets[0].IsSelected);

        list.SizePresets[2].ChooseCommand.Execute(null);
        Assert.AreEqual(100, list.MinSizeMegabytes);
        Assert.AreEqual("LargeFiles_FromFormat(100 MB)", list.SizeChipText);
        Assert.IsTrue(list.SizePresets[2].IsSelected);
        Assert.IsFalse(list.SizePresets[0].IsSelected);
        Assert.IsTrue(double.IsNaN(list.CustomMegabytes));
        Assert.IsEmpty(list.Items);

        list.CustomMegabytes = double.NaN; // an empty box leaves the preset alone
        Assert.AreEqual(100, list.MinSizeMegabytes);

        list.CustomMegabytes = 0.0002;
        Assert.AreEqual(0.0002, list.CustomMegabytes);
        Assert.DoesNotContain(p => p.IsSelected, list.SizePresets);
        Assert.HasCount(2, list.Items);

        list.CustomMegabytes = double.NaN;
        Assert.AreEqual("LargeFiles_AnySize", list.SizeChipText);
        Assert.HasCount(4, list.Items);
        Assert.IsTrue(list.SizePresets[4].Label.EndsWith("GB", StringComparison.Ordinal));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public async Task Row_LongFolderPathKeepsItsEnd_ForAMiddleEllipsis()
    {
        const string Folder = "a-rather-long-folder-name";
        var tree = new FileTree(@"C:\Deep", NodeData.Directory());
        var outer = tree.AddChild(tree.Root, Folder, NodeData.Directory());
        var inner = tree.AddChild(outer, "inner", NodeData.Directory());
        tree.AddChild(inner, "f.dat", NodeData.File(5, 5));
        tree.Complete(attributeHardLinks: false);

        var row = (await CreateAsync(tree)).LargeFiles.Items[0];

        Assert.AreEqual(Folder + @"\inner", row.DetailText + row.DetailTail);
        Assert.AreEqual(18, row.DetailTail.Length);
        Assert.AreEqual(row.ModifiedText, row.RightText);
        Assert.AreEqual(1d, row.Fraction, 1e-9);
        Assert.IsTrue(row.ToolTip.StartsWith(@"C:\Deep\" + Folder, StringComparison.Ordinal));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public async Task MinSizeFilter_InUiUnits_ResetByEmptyOrZero()
    {
        var r = await CreateAsync();

        r.LargeFiles.MinSizeMegabytes = 0.0002; // 0.0002 × 1024² = 209.7 → at least 210 bytes
        Assert.AreSequenceEqual(["a.bin", "z.txt"], Names(r));
        Assert.AreEqual("LargeFiles_SummaryFormat(2|4|Work)", r.LargeFiles.SummaryText);

        r.LargeFiles.MinSizeMegabytes = 1;
        Assert.IsEmpty(r.LargeFiles.Items);

        r.LargeFiles.MinSizeMegabytes = double.NaN;
        Assert.HasCount(4, r.LargeFiles.Items);

        r.LargeFiles.MinSizeMegabytes = 0;
        Assert.HasCount(4, r.LargeFiles.Items);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public async Task Selection_DrivesActions_ResetByFilter_AndByTabSwitch()
    {
        var r = await CreateAsync();
        r.ActivatePane(ActivePane.LargeFiles);

        r.LargeFiles.SetSelectedRanges([(2, 3), (0, 0)]);

        Assert.AreSequenceEqual(["a.bin", "c.bin", "b.bin"], r.LargeFiles.SelectedRows.Select(x => x.Name));
        Assert.AreSequenceEqual(r.LargeFiles.SelectedRows.Select(x => x.Id), r.Actions.Selection);

        r.LargeFiles.MinSizeMegabytes = 0.0002;
        Assert.IsEmpty(r.LargeFiles.SelectedRows);
        Assert.AreSequenceEqual([r.Tree.Root], r.Actions.Selection);

        r.LargeFiles.SetSelectedRanges([(0, 0)]);
        r.IsLargeFilesTab = false; // a hidden list must not drive Del
        Assert.AreEqual(ActivePane.Content, r.ActivePane);
        Assert.AreSequenceEqual([r.Tree.Root], r.Actions.Selection);

        r.IsLargeFilesTab = true;
        Assert.AreEqual(ActivePane.LargeFiles, r.ActivePane);
        Assert.AreEqual("a.bin", r.Tree.GetName(r.Actions.Selection[0]).ToString());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public async Task SetSelectedRows_IgnoresForeignRows()
    {
        var r = await CreateAsync();
        var foreign = (await CreateAsync()).LargeFiles.Items[0];

        r.LargeFiles.SetSelectedRows([foreign]);

        Assert.IsEmpty(r.LargeFiles.SelectedRows);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public async Task Activate_OpensFile()
    {
        var r = await CreateAsync();
        r.LargeFiles.SetSelectedRanges([(2, 2)]);

        r.LargeFiles.ActivateSelectedCommand.Execute(null);
        await r.LargeFiles.LastActivation;

        Assert.AreSequenceEqual([@"D:\Work\big\sub\c.bin"], _fake.Shell.Opened);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public async Task DeleteFromList_RemovedFilesGone_ListRebuilt()
    {
        var r = await CreateAsync();
        r.ActivatePane(ActivePane.LargeFiles);
        r.LargeFiles.SetSelectedRanges([(0, 0), (2, 2)]);
        _fake.Shell.DeleteHandler = p => Task.FromResult(FakeShell.Uniform(p, DeleteOutcome.Recycled));

        await r.Actions.DeleteAsync();
        await r.LargeFilesLoad;

        Assert.AreSequenceEqual([@"D:\Work\big\a.bin", @"D:\Work\big\sub\c.bin"], _fake.Shell.Deletes[0]);
        Assert.AreSequenceEqual(["z.txt", "b.bin"], Names(r));
        Assert.AreEqual("LargeFiles_SummaryFormat(2|2|Work)", r.LargeFiles.SummaryText);
        Assert.AreSequenceEqual([r.Tree.Root], r.Actions.Selection);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public async Task Detach_ReleasesRows()
    {
        var r = await CreateAsync();
        r.LargeFiles.SetSelectedRanges([(0, 0)]);

        r.Detach();

        Assert.IsEmpty(r.LargeFiles.Items);
        Assert.IsEmpty(r.LargeFiles.SelectedRows);
        Assert.IsTrue(r.LargeFiles.Focus.IsNone);
        Assert.AreEqual(string.Empty, r.LargeFiles.SummaryText);
    }
}
