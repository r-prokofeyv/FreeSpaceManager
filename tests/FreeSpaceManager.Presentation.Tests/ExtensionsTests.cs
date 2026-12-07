using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>"Types → Extensions" (FR-LIST-04, UX-07): totals per extension, sorting, click → files with the extension.</summary>
[TestClass]
public sealed class ExtensionsTests
{
    private readonly FakeActions _fake = new();

    private ResultsViewModel Create(FileTree? tree = null) =>
        new(Trees.Result(tree ?? Trees.Sample()), new DisplayContext(new FakeStrings()), null, _fake.Services, categories: FakeTypeHint.Classifier);

    /// <summary>"Extensions" tab shown and built.</summary>
    private async Task<ResultsViewModel> CreateAsync(FileTree? tree = null)
    {
        var r = Create(tree);
        await r.ContentLoad;
        r.IsExtensionsMode = true;
        r.SelectedTab = DetailsTab.Types;
        await r.ExtensionsLoad;
        return r;
    }

    private static string[] Rows(ResultsViewModel r) => [.. r.Extensions.Items.Select(i => $"{i.Extension}:{i.Size}:{i.Count}:{i.Average}")];

    /// <summary>Mixed case, no extension, a System file, nested folders.</summary>
    private static FileTree Mixed()
    {
        var tree = new FileTree(@"C:\", NodeData.Directory());
        var sub = tree.AddChild(tree.Root, "sub", NodeData.Directory());
        tree.AddChild(tree.Root, "a.ISO", NodeData.File(400, 400));
        tree.AddChild(sub, "b.iso", NodeData.File(201, 201));
        tree.AddChild(sub, "README", NodeData.File(7, 7));
        tree.AddChild(sub, "disk.vhdx", NodeData.File(900, 900) with { Attributes = FileAttributeBits.System });
        tree.AddChild(tree.Root, "c.txt", NodeData.File(30, 30));
        tree.Complete(attributeHardLinks: false);
        return tree;
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    public async Task Shown_RowsPerExtension_LargestFirst_WithCategoryAndAverage()
    {
        var r = await CreateAsync();

        Assert.AreSequenceEqual([".bin:750:3:250", ".txt:250:1:250"], Rows(r));
        var bin = r.Extensions.Items[0];
        Assert.AreEqual(FileCategory.Other, bin.Category);
        Assert.AreEqual("Category_Other", bin.CategoryName);
        Assert.AreEqual(FileCategoryClassifier.Default.GetColor(FileCategory.Other), bin.Color);
        Assert.AreEqual("750 B", bin.SizeText);
        Assert.AreEqual("250 B", bin.AverageText);
        Assert.AreEqual(FileCategory.Documents, r.Extensions.Items[1].Category);
        Assert.IsTrue(r.IsExtensionsView);
        Assert.IsFalse(r.Extensions.IsLoading);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    public async Task Sums_MatchFolderFiles_CaseInsensitive_NoExtensionRow()
    {
        var r = await CreateAsync(Mixed());

        Assert.AreSequenceEqual(
            [".vhdx:900:1:900", ".iso:601:2:300", ".txt:30:1:30", "Extensions_None:7:1:7"],
            Rows(r));
        var root = r.Tree.GetInfo(r.Tree.Root);
        Assert.AreEqual(root.Allocated, r.Extensions.Items.Sum(i => i.Size));
        Assert.AreEqual(root.FileCount, r.Extensions.Items.Sum(i => i.Count));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    public async Task Sums_MatchFolderFiles_InSubfolderFocus()
    {
        var r = await CreateAsync(Mixed());

        r.NavigateTo(Trees.Find(r.Tree, "sub"));
        await r.ExtensionsLoad;

        var sub = r.Tree.GetInfo(r.Extensions.Focus);
        Assert.AreEqual(sub.Allocated, r.Extensions.Items.Sum(i => i.Size));
        Assert.AreEqual(sub.FileCount, r.Extensions.Items.Sum(i => i.Count));
        Assert.HasCount(3, r.Extensions.Items);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    public async Task SortMenu_NewOrderLargestFirst_SameAgainFlips()
    {
        var r = await CreateAsync(Mixed());
        Assert.AreEqual("Content_SortBySize", r.Extensions.SortText);

        r.Extensions.SortByFilesCommand.Execute(null);
        Assert.IsTrue(r.Extensions.SortDescending);
        Assert.AreEqual("Content_SortByFiles", r.Extensions.SortText);
        Assert.AreEqual(".iso", r.Extensions.Items[0].Extension);
        Assert.AreNotEqual(string.Empty, r.Extensions.FilesSortGlyph);
        Assert.AreEqual(string.Empty, r.Extensions.SizeSortGlyph);

        r.Extensions.SortByAverageCommand.Execute(null);
        r.Extensions.SortByAverageCommand.Execute(null);
        Assert.IsFalse(r.Extensions.SortDescending);
        Assert.AreEqual("Extensions_SortByAverage", r.Extensions.SortText);
        Assert.AreEqual("Extensions_None", r.Extensions.Items[0].Extension);

        r.Extensions.SortBySizeCommand.Execute(null);
        Assert.AreEqual(ExtensionSortColumn.Size, r.Extensions.SortColumn);
        Assert.AreEqual(".vhdx", r.Extensions.Items[0].Extension);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    public async Task Row_TileShowsExtension_NameIsCategory_NoExtensionOneRow()
    {
        var r = await CreateAsync(Mixed());

        var iso = r.Extensions.Items.Single(i => i.Extension == ".iso");
        Assert.AreEqual(".iso", iso.TileText);
        Assert.AreEqual(iso.CategoryName, iso.Name);
        Assert.AreEqual("Extensions_DetailFormat(2|300 B)", iso.DetailText);
        Assert.AreEqual(iso.PercentText, iso.RightText);

        var none = r.Extensions.Items.Single(i => i.Size == 7);
        Assert.AreEqual("—", none.TileText);
        Assert.AreEqual("Extensions_None", none.Name);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    public async Task Mode_RememberedAcrossScans()
    {
        var memory = new TypesViewMemory();
        var first = new ResultsViewModel(Trees.Result(Trees.Sample()), new DisplayContext(new FakeStrings()), null, _fake.Services) { TypesView = memory };
        first.IsExtensionsMode = true;
        first.IsCategoriesMode = false; // unchecking a segment alone changes nothing

        var second = new ResultsViewModel(Trees.Result(Trees.Sample()), new DisplayContext(new FakeStrings()), null, _fake.Services) { TypesView = memory };

        Assert.IsTrue(second.IsExtensionsMode);
        Assert.IsFalse(second.IsCategoriesMode);
        Assert.IsFalse(second.IsExtensionsView); // "Types" is not the shown tab
        await Task.WhenAll(first.ContentLoad, second.ContentLoad);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    public async Task Hidden_NothingComputed_UntilShown_ThenCurrentFocus()
    {
        var r = Create();
        await r.ContentLoad;
        r.NavigateTo(Trees.Find(r.Tree, "big"));
        await r.ExtensionsLoad;
        Assert.IsEmpty(r.Extensions.Items);

        r.IsExtensionsMode = true;
        r.SelectedTab = DetailsTab.Types;
        await r.ExtensionsLoad;

        Assert.AreSequenceEqual([".bin:700:2:350"], Rows(r));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    public async Task ShowFiles_OpensLargeFilesWithExtension_ReplacesCategory_ClearReturnsAll()
    {
        var r = await CreateAsync(Mixed());
        await r.LargeFiles.SetCategoryFilterAsync(FileCategory.Documents);

        r.Extensions.ShowFilesCommand.Execute(r.Extensions.Items.Single(i => i.Extension == ".iso"));
        await r.LargeFilesLoad;

        Assert.IsTrue(r.IsLargeFilesTab);
        Assert.IsNull(r.LargeFiles.CategoryFilter);
        Assert.IsTrue(r.LargeFiles.HasFilter);
        Assert.AreEqual(".iso", r.LargeFiles.FilterText);
        Assert.AreSequenceEqual(["a.ISO", "b.iso"], r.LargeFiles.Items.Select(i => i.Name));
        Assert.AreEqual("LargeFiles_SummaryFormat(2|2|C:)", r.LargeFiles.SummaryText);

        await r.LargeFiles.SetCategoryFilterAsync(FileCategory.Documents);
        Assert.IsNull(r.LargeFiles.ExtensionFilter);
        Assert.AreEqual("Category_Documents", r.LargeFiles.FilterText);

        await r.LargeFiles.ClearFilterCommand.ExecuteAsync(null);

        Assert.IsFalse(r.LargeFiles.HasFilter);
        Assert.AreEqual(string.Empty, r.LargeFiles.FilterText);
        Assert.HasCount(5, r.LargeFiles.Items);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    public async Task ShowFiles_NoExtensionRow_FilterText()
    {
        var r = await CreateAsync(Mixed());

        r.Extensions.ShowFilesCommand.Execute(r.Extensions.Items.Single(i => i.Count == 1 && i.Size == 7));
        await r.LargeFilesLoad;

        Assert.AreEqual("Extensions_None", r.LargeFiles.FilterText);
        Assert.AreSequenceEqual(["README"], r.LargeFiles.Items.Select(i => i.Name));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    public async Task FocusChange_WhileBuilding_LastFocusWins()
    {
        var r = await CreateAsync(Mixed());

        var first = r.Extensions.LoadAsync(r.Tree.Root);
        r.NavigateTo(Trees.Find(r.Tree, "sub"));
        await first;
        await r.ExtensionsLoad;

        Assert.HasCount(3, r.Extensions.Items);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    public async Task Detach_ReleasesRows()
    {
        var r = await CreateAsync();

        r.Detach();

        Assert.IsEmpty(r.Extensions.Items);
        Assert.IsTrue(r.Extensions.Focus.IsNone);
    }
}
