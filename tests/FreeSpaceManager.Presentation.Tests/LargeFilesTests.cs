using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Shell;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>"Large files" tab (FR-LIST-02, UX-07): background build, focus changes, sorting, filter, selection, actions.</summary>
[TestClass]
public sealed class LargeFilesTests
{
    private readonly FakeActions _fake = new();

    /// <summary>Sample tree, "Large files" tab shown and built.</summary>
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

        CollectionAssert.AreEqual(new[] { "a.bin", "z.txt", "c.bin", "b.bin" }, Names(r));
        var c = r.LargeFiles.Items[2];
        Assert.AreEqual(@"big\sub", c.Path);
        Assert.AreEqual("Category_Other", c.Type);
        Assert.AreEqual("100 B", c.SizeText);
        Assert.AreEqual(2, c.Index);
        Assert.AreEqual(string.Empty, r.LargeFiles.Items[1].Path);
        Assert.AreEqual(@"c.bin, 100 B, big\sub", c.ToString());
        Assert.AreEqual("LargeFiles_SummaryFormat(4|4)", r.LargeFiles.SummaryText);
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

        CollectionAssert.AreEqual(new[] { "a.bin", "c.bin" }, Names(r));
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

        CollectionAssert.AreEqual(new[] { "b.bin" }, Names(r));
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
        Assert.AreEqual("LargeFiles_SummaryFormat(1,000|1,500)", r.LargeFiles.SummaryText);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public async Task SortBy_Columns_DefaultDirections_AndToggle()
    {
        var r = await CreateAsync();
        var list = r.LargeFiles;

        list.SortBy(LargeFileSortColumn.Name);
        CollectionAssert.AreEqual(new[] { "a.bin", "b.bin", "c.bin", "z.txt" }, Names(r));
        Assert.IsFalse(list.SortDescending);

        list.SortBy(LargeFileSortColumn.Name);
        CollectionAssert.AreEqual(new[] { "z.txt", "c.bin", "b.bin", "a.bin" }, Names(r));

        list.SortBy(LargeFileSortColumn.Path);
        CollectionAssert.AreEqual(new[] { "z.txt", "a.bin", "c.bin", "b.bin" }, Names(r)); // "", big, big\sub, small

        list.SortBy(LargeFileSortColumn.Type);
        CollectionAssert.AreEqual(new[] { "z.txt", "a.bin", "c.bin", "b.bin" }, Names(r)); // Documents < Other; ties keep size order

        list.SortBy(LargeFileSortColumn.Modified);
        Assert.IsTrue(list.SortDescending);
        CollectionAssert.AreEqual(new[] { "c.bin", "a.bin", "b.bin", "z.txt" }, Names(r));

        list.SortBy(LargeFileSortColumn.Size);
        CollectionAssert.AreEqual(new[] { "a.bin", "z.txt", "c.bin", "b.bin" }, Names(r));
        list.SortBy(LargeFileSortColumn.Size);
        CollectionAssert.AreEqual(new[] { "b.bin", "c.bin", "z.txt", "a.bin" }, Names(r));
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, r.LargeFiles.Items.Select(i => i.Index).ToArray());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public async Task MinSizeFilter_InUiUnits_ResetByEmptyOrZero()
    {
        var r = await CreateAsync();

        r.LargeFiles.MinSizeMegabytes = 0.0002; // 0.0002 × 1024² = 209.7 → at least 210 bytes
        CollectionAssert.AreEqual(new[] { "a.bin", "z.txt" }, Names(r));
        Assert.AreEqual("LargeFiles_SummaryFormat(2|4)", r.LargeFiles.SummaryText);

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

        CollectionAssert.AreEqual(new[] { "a.bin", "c.bin", "b.bin" }, r.LargeFiles.SelectedRows.Select(x => x.Name).ToArray());
        CollectionAssert.AreEqual(r.LargeFiles.SelectedRows.Select(x => x.Id).ToArray(), r.Actions.Selection.ToArray());

        r.LargeFiles.MinSizeMegabytes = 0.0002;
        Assert.IsEmpty(r.LargeFiles.SelectedRows);
        CollectionAssert.AreEqual(new[] { r.Tree.Root }, r.Actions.Selection.ToArray());

        r.LargeFiles.SetSelectedRanges([(0, 0)]);
        r.IsLargeFilesTab = false; // a hidden list must not drive Del
        Assert.AreEqual(ActivePane.Content, r.ActivePane);
        CollectionAssert.AreEqual(new[] { r.Tree.Root }, r.Actions.Selection.ToArray());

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

        CollectionAssert.AreEqual(new[] { @"D:\Work\big\sub\c.bin" }, _fake.Shell.Opened);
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

        CollectionAssert.AreEqual(new[] { @"D:\Work\big\a.bin", @"D:\Work\big\sub\c.bin" }, _fake.Shell.Deletes[0].ToArray());
        CollectionAssert.AreEqual(new[] { "z.txt", "b.bin" }, Names(r));
        Assert.AreEqual("LargeFiles_SummaryFormat(2|2)", r.LargeFiles.SummaryText);
        CollectionAssert.AreEqual(new[] { r.Tree.Root }, r.Actions.Selection.ToArray());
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
