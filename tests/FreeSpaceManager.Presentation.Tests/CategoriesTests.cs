using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>"Types" tab (FR-LIST-03, UX-07): totals per category, background build, click → files of the category.</summary>
[TestClass]
public sealed class CategoriesTests
{
    private readonly FakeActions _fake = new();

    /// <summary>Sample tree (three .bin — Other, z.txt — Documents via the Windows hint), "Types" tab shown and built.</summary>
    private async Task<ResultsViewModel> CreateAsync(FileTree? tree = null)
    {
        var r = new ResultsViewModel(Trees.Result(tree ?? Trees.Sample()), new DisplayContext(new FakeStrings()), null, _fake.Services, categories: FakeTypeHint.Classifier);
        await r.ContentLoad;
        r.SelectedTab = DetailsTab.Types;
        await r.CategoriesLoad;
        return r;
    }

    private static string[] Rows(ResultsViewModel r) => [.. r.Categories.Items.Select(i => $"{i.Category}:{i.Size}:{i.Count}")];

    /// <summary>Expands the category and clicks "All files of the category".</summary>
    private static void ShowCategory(ResultsViewModel r, int index)
    {
        var category = r.Categories.Items[index];
        r.Categories.ClickCommand.Execute(category);
        r.Categories.ClickCommand.Execute(category.Children[^1]);
    }

    private static string[] Shown(ResultsViewModel r) => [.. r.Categories.Rows.Select(row => row switch
    {
        CategoryRowViewModel c => c.Category.ToString(),
        CategoryExtensionRowViewModel e => "  " + e.Extension,
        CategoryFilesRowViewModel f => "  all " + f.Category,
        _ => "?",
    })];

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public async Task Click_ExpandsOneCategoryAtATime_AndCollapsesIt()
    {
        var r = await CreateAsync();
        Assert.AreSequenceEqual(["Other", "Documents"], Shown(r));

        r.Categories.ClickCommand.Execute(r.Categories.Items[0]);
        Assert.AreSequenceEqual(["Other", "  .bin", "  all Other", "Documents"], Shown(r));
        Assert.IsTrue(r.Categories.Items[0].IsExpanded);

        r.Categories.ClickCommand.Execute(r.Categories.Items[1]);
        Assert.AreSequenceEqual(["Other", "Documents", "  .txt", "  all Documents"], Shown(r));
        Assert.IsFalse(r.Categories.Items[0].IsExpanded);

        r.Categories.ClickCommand.Execute(r.Categories.Items[1]);
        Assert.AreSequenceEqual(["Other", "Documents"], Shown(r));
        r.Categories.ClickCommand.Execute(null);
        Assert.HasCount(2, r.Categories.Rows);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public async Task Expanded_StaysExpanded_AcrossFocusChange()
    {
        var r = await CreateAsync();
        r.Categories.ClickCommand.Execute(r.Categories.Items[0]); // Other

        r.NavigateTo(Trees.Find(r.Tree, "big"));
        await r.CategoriesLoad;

        Assert.AreSequenceEqual(["Other", "  .bin", "  all Other"], Shown(r));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    public async Task Grouping_ExtensionsUnderTheirCategory_NoExtensionOneRow_ClickOpensFiles()
    {
        var tree = new FileTree(@"C:\", NodeData.Directory());
        tree.AddChild(tree.Root, "a.txt", NodeData.File(10, 10));
        tree.AddChild(tree.Root, "README", NodeData.File(5, 5));
        tree.AddChild(tree.Root, "LICENSE", NodeData.File(3, 3));
        tree.AddChild(tree.Root, "b.bin", NodeData.File(20, 20));
        tree.Complete(attributeHardLinks: false);
        var r = await CreateAsync(tree);
        var other = r.Categories.Items.Single(c => c.Category == FileCategory.Other);

        var extensions = other.Children.OfType<CategoryExtensionRowViewModel>().ToList();
        Assert.AreSequenceEqual([".bin", "Extensions_None"], extensions.Select(e => e.Extension));
        Assert.AreEqual(20d / 28, extensions[0].Fraction, 1e-9); // share of the category

        r.Categories.ClickCommand.Execute(other);
        r.Categories.ClickCommand.Execute(extensions[1]);
        await r.LargeFilesLoad;

        Assert.IsTrue(r.IsLargeFilesTab);
        Assert.AreEqual("Extensions_None", r.LargeFiles.FilterText);
        Assert.IsNull(r.LargeFiles.CategoryFilter);
        Assert.AreSequenceEqual(["README", "LICENSE"], r.LargeFiles.Items.Select(i => i.Name));
        Assert.AreEqual(FileCategoryClassifier.Default.GetColor(FileCategory.Other), r.LargeFiles.FilterColor);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public async Task Shown_NonEmptyCategories_LargestFirst_WithShareAndColor()
    {
        var r = await CreateAsync();

        Assert.AreSequenceEqual(["Other:750:3", "Documents:250:1"], Rows(r));
        var other = r.Categories.Items[0];
        Assert.AreEqual("Category_Other", other.Name);
        Assert.AreEqual(0.75, other.Fraction, 1e-9);
        Assert.AreEqual("75.0%", other.PercentText);
        Assert.AreEqual("750 B", other.SizeText);
        Assert.AreEqual("Categories_FilesFormat(3)", other.FilesText);
        Assert.AreEqual(FileCategoryClassifier.Default.GetColor(FileCategory.Other), other.Color);
        Assert.IsTrue(r.IsCategoriesView);
        Assert.IsFalse(r.IsContentTab);
        Assert.IsFalse(r.Categories.IsLoading);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public async Task Hidden_NothingComputed_UntilShown_ThenCurrentFocus()
    {
        var r = new ResultsViewModel(Trees.Result(Trees.Sample()), new DisplayContext(new FakeStrings()), null, _fake.Services, categories: FakeTypeHint.Classifier);
        await r.ContentLoad;
        r.NavigateTo(Trees.Find(r.Tree, "big"));
        await r.CategoriesLoad;
        Assert.IsEmpty(r.Categories.Items);

        r.SelectedTab = DetailsTab.Types;
        await r.CategoriesLoad;

        Assert.AreSequenceEqual(["Other:700:2"], Rows(r));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public async Task SystemAttribute_CountsAsSystem_NotByExtension()
    {
        var tree = new FileTree(@"C:\", NodeData.Directory());
        tree.AddChild(tree.Root, "a.txt", NodeData.File(10, 10));
        tree.AddChild(tree.Root, "pagefile.txt", NodeData.File(90, 90) with { Attributes = FileAttributeBits.System | FileAttributeBits.Hidden });
        tree.Complete(attributeHardLinks: false);

        var r = await CreateAsync(tree);

        Assert.AreSequenceEqual(["System:90:1", "Documents:10:1"], Rows(r));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public async Task ShowFiles_OpensLargeFilesWithCategory_ClearReturnsAll()
    {
        var r = await CreateAsync();

        ShowCategory(r, 1); // Documents
        await r.LargeFilesLoad;

        Assert.IsTrue(r.IsLargeFilesTab);
        Assert.AreEqual(FileCategory.Documents, r.LargeFiles.CategoryFilter);
        Assert.IsTrue(r.LargeFiles.HasFilter);
        Assert.AreEqual("Category_Documents", r.LargeFiles.FilterText);
        Assert.AreSequenceEqual(["z.txt"], r.LargeFiles.Items.Select(i => i.Name));
        Assert.AreEqual("Category_Documents", r.LargeFiles.Items[0].Type);
        Assert.AreEqual("LargeFiles_SummaryFormat(1|1|Work)", r.LargeFiles.SummaryText);

        await r.LargeFiles.ClearFilterCommand.ExecuteAsync(null);

        Assert.IsFalse(r.LargeFiles.HasFilter);
        Assert.AreEqual(string.Empty, r.LargeFiles.FilterText);
        Assert.HasCount(4, r.LargeFiles.Items);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public async Task CategoryFilter_KeptAcrossFocusChange()
    {
        var r = await CreateAsync();
        ShowCategory(r, 0); // Other
        await r.LargeFilesLoad;

        r.NavigateTo(Trees.Find(r.Tree, "small"));
        await r.LargeFilesLoad;

        Assert.AreSequenceEqual(["b.bin"], r.LargeFiles.Items.Select(i => i.Name));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public async Task TypesTab_HiddenListPassesRole_ToFocus()
    {
        var r = new ResultsViewModel(Trees.Result(Trees.Sample()), new DisplayContext(new FakeStrings()), null, _fake.Services, categories: FakeTypeHint.Classifier);
        await r.ContentLoad;
        r.ActivatePane(ActivePane.Content);

        r.SelectedTab = DetailsTab.Types;

        Assert.AreEqual(ActivePane.Tree, r.ActivePane); // Del must not act on the hidden "Contents" selection
        await r.CategoriesLoad;
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public async Task Detach_ReleasesRows()
    {
        var r = await CreateAsync();

        r.Detach();

        Assert.IsEmpty(r.Categories.Items);
        Assert.IsTrue(r.Categories.Focus.IsNone);
    }
}
