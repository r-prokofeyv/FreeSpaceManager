namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// The "Files" (FR-LIST-02) and "Types" (FR-LIST-03, FR-LIST-04) tabs as the user works with them: menu, double click,
/// size and sort menus, click → files with a chip. Everything lives in <c>%TEMP%\FsmCheck-&lt;GUID&gt;</c>.
/// </summary>
[TestClass]
public sealed class DetailsTabsTests
{
    private static readonly string[] LargeFilesMenu =
        ["LargeFilesMenuOpen", "LargeFilesMenuShowInExplorer", "LargeFilesMenuCopyPath", "LargeFilesMenuDelete", "LargeFilesMenuProperties"];

    /// <summary>I4.1: files from subfolders are listed largest first; the menu of a row offers every action.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public void LargeFiles_ListsNestedFilesLargestFirst_MenuOffersAllActions()
    {
        AppSession.RequireUiTests();
        using var folder = TestFolder.InTemp();
        string small = folder.AddFile(TestFolder.NewName(), 100_000);
        string sub = folder.AddFolder(TestFolder.NewName(string.Empty));
        string large = Path.GetFileName(folder.AddFile(Path.Combine(sub, TestFolder.NewName()), 300_000));
        using var app = AppSession.Scan(folder.LocalPath);

        app.SelectTab("LargeFilesTab");
        var rows = AppSession.WaitFor(() => app.RowTexts(AppSession.LargeFilesList) is { Count: 2 } r ? r : null, "two large files");
        Assert.StartsWith(large, rows[0], "the larger file, from a subfolder, comes first");
        Assert.StartsWith(small, rows[1]);

        app.RightClick(large, AppSession.LargeFilesList);
        var enabled = app.MenuItemsEnabled(LargeFilesMenu);
        app.CloseMenu();

        Assert.AreSequenceEqual(LargeFilesMenu.Select(_ => true), enabled.Values, string.Join(", ", enabled));
        Assert.AreEqual(large, app.SelectedName(), "the menu acts on the clicked row");
    }

    /// <summary>I4.1: "Delete" from the menu of "Files" sends the file to the Recycle Bin; the row leaves the list.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    [TestProperty("Requirement", "FR-ACT-06")]
    public void LargeFiles_MenuDelete_RemovesFile()
    {
        AppSession.RequireUiTests();
        using var folder = TestFolder.InTemp();
        string file = folder.AddFile(TestFolder.NewName(), 200_000);
        string kept = folder.AddFile(TestFolder.NewName(), 100_000);
        using var app = AppSession.Scan(folder.LocalPath);
        app.SelectTab("LargeFilesTab");

        app.RightClick(file, AppSession.LargeFilesList);
        if (WindowsShell.ConfirmsRecycle)
        {
            app.CloseMenu();
            Assert.Inconclusive("The Windows delete confirmation is on: the test answers the app's question (ADR-019), turn it off.");
        }

        app.InvokeMenuItem("LargeFilesMenuDelete");
        app.Invoke("PrimaryButton");

        app.WaitRowGone(AppSession.LargeFilesList, file);
        Assert.IsFalse(folder.FileExists(file));
        Assert.IsTrue(WindowsShell.RecycleBinContains(file));
        Assert.IsTrue(app.HasRow(AppSession.LargeFilesList, kept));
    }

    /// <summary>I4.1: double click opens the file as File Explorer does (FR-ACT-01): a shortcut to a folder opens that folder.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    [TestProperty("Requirement", "FR-ACT-01")]
    public void LargeFiles_DoubleClick_Opens()
    {
        AppSession.RequireUiTests();
        using var folder = TestFolder.InTemp();
        string target = folder.AddFolder(TestFolder.NewName(string.Empty));
        string link = TestFolder.NewName(".lnk");
        WindowsShell.CreateShortcut(Path.Combine(folder.LocalPath, link), Path.Combine(folder.LocalPath, target));
        using var app = AppSession.Scan(folder.LocalPath);
        app.SelectTab("LargeFilesTab");

        app.DoubleClick(link, AppSession.LargeFilesList);

        Assert.IsTrue(
            WindowsShell.CloseExplorerWindow(Path.Combine(folder.LocalPath, target), TimeSpan.FromSeconds(15)),
            "double click must open the shortcut: a File Explorer window with its folder");
    }

    /// <summary>Enter on a row opens the file like a double click (FR-ACT-01, UX-09): the row itself takes the key first.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    [TestProperty("Requirement", "FR-ACT-01")]
    public void LargeFiles_Enter_Opens()
    {
        AppSession.RequireUiTests();
        using var folder = TestFolder.InTemp();
        string target = folder.AddFolder(TestFolder.NewName(string.Empty));
        string link = TestFolder.NewName(".lnk");
        WindowsShell.CreateShortcut(Path.Combine(folder.LocalPath, link), Path.Combine(folder.LocalPath, target));
        using var app = AppSession.Scan(folder.LocalPath);
        app.SelectTab("LargeFilesTab");
        app.Click(link, AppSession.LargeFilesList);

        app.Press(0x0D); // VK_RETURN

        Assert.IsTrue(
            WindowsShell.CloseExplorerWindow(Path.Combine(folder.LocalPath, target), TimeSpan.FromSeconds(15)),
            "Enter must open the shortcut: a File Explorer window with its folder");
    }

    /// <summary>The sort menu of the extensions: a new order is largest first, the same one again flips it.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    public void Extensions_SortMenu()
    {
        AppSession.RequireUiTests();
        using var folder = ExtensionsFolder();
        using var app = AppSession.Scan(folder.LocalPath);
        OpenExtensions(app);

        app.Sort("ExtensionsSortButton", "ExtensionsSortByFiles");
        Assert.AreSequenceEqual([".fsmaaa", ".fsmccc", ".fsmbbb"], Extensions(app), "files, descending");

        app.Sort("ExtensionsSortButton", "ExtensionsSortByFiles");
        Assert.AreSequenceEqual([".fsmbbb", ".fsmccc", ".fsmaaa"], Extensions(app), "files, ascending");

        app.Sort("ExtensionsSortButton", "ExtensionsSortByAverage");
        app.Sort("ExtensionsSortButton", "ExtensionsSortByAverage");
        Assert.AreSequenceEqual([".fsmaaa", ".fsmccc", ".fsmbbb"], Extensions(app), "average, ascending");

        app.Sort("ExtensionsSortButton", "ExtensionsSortBySize");
        Assert.AreSequenceEqual([".fsmbbb", ".fsmccc", ".fsmaaa"], Extensions(app), "size, descending");
    }

    /// <summary>A category expands into its extensions; an extension and "All files of the category" open "Files".</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    [TestProperty("Requirement", "FR-LIST-04")]
    public void Categories_Expand_ExtensionAndAllFiles_OpenFiles()
    {
        AppSession.RequireUiTests();
        using var folder = ExtensionsFolder();
        using var app = AppSession.Scan(folder.LocalPath);
        app.SelectTab("CategoriesTab");
        var collapsed = AppSession.WaitFor(() => app.RowNames(AppSession.CategoriesList) is { Count: 1 } r ? r : null, "one category");
        string category = collapsed[0].Split(", ")[0];

        app.Click(category, AppSession.CategoriesList);
        var expanded = AppSession.WaitFor(() => app.RowNames(AppSession.CategoriesList) is { Count: 5 } r ? r : null, "three extensions and \"All files\"");
        Assert.StartsWith(".fsmbbb,", expanded[1], "the extensions come largest first");
        app.Click(".fsmccc", AppSession.CategoriesList);

        app.WaitShown("LargeFilesFilterButton", TimeSpan.FromSeconds(10));
        Assert.Contains(".fsmccc", app.Texts("LargeFilesFilterButton"), "the chip names the extension");
        AppSession.WaitFor(() => app.RowTexts(AppSession.LargeFilesList) is { Count: 2 } r ? r : null, "the two .fsmccc files");

        app.SelectTab("CategoriesTab");
        app.Click(expanded[4], AppSession.CategoriesList);

        AppSession.WaitFor(() => app.Texts("LargeFilesFilterButton").Contains(category, StringComparison.Ordinal) ? category : null, "the chip names the category");
        AppSession.WaitFor(() => app.RowTexts(AppSession.LargeFilesList) is { Count: 6 } r ? r : null, "all six files of the category");
    }

    /// <summary>"Files": the sort menu and the size chip work on the list; the footer follows.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-02")]
    public void Files_SortMenuAndSizeChip()
    {
        AppSession.RequireUiTests();
        using var folder = TestFolder.InTemp();
        string second = folder.AddFile("b" + TestFolder.NewName(), 200_000);
        string first = folder.AddFile("a" + TestFolder.NewName(), 100_000);
        using var app = AppSession.Scan(folder.LocalPath);
        app.SelectTab("LargeFilesTab");
        AppSession.WaitFor(() => app.RowTexts(AppSession.LargeFilesList) is { Count: 2 } r ? r : null, "two files");

        app.Sort("LargeFilesSortButton", "LargeFilesSortByName");
        var rows = app.RowTexts(AppSession.LargeFilesList);
        Assert.StartsWith(first, rows[0], "by name, ascending");
        Assert.StartsWith(second, rows[1]);

        app.Invoke("LargeFilesMinSize");
        app.SelectInFlyout("10 ");

        app.WaitRowGone(AppSession.LargeFilesList, first);
        Assert.IsEmpty(app.RowTexts(AppSession.LargeFilesList), "no file is 10 MB");
        Assert.Contains("10 ", app.Texts("LargeFilesMinSize"), "the chip names the size");
    }

    /// <summary>A row click in "Extensions" shows "Files" of that extension with a chip; the chip click removes the filter.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    [TestProperty("Requirement", "FR-LIST-02")]
    public void Extensions_RowClick_ShowsItsFilesWithChip()
    {
        AppSession.RequireUiTests();
        using var folder = ExtensionsFolder();
        using var app = AppSession.Scan(folder.LocalPath);
        OpenExtensions(app);

        app.Click(".fsmccc", AppSession.ExtensionsList);

        app.WaitShown("LargeFilesFilterButton", TimeSpan.FromSeconds(10));
        Assert.Contains(".fsmccc", app.Texts("LargeFilesFilterButton"), "the chip names the extension");
        var filtered = AppSession.WaitFor(() => app.RowTexts(AppSession.LargeFilesList) is { Count: 2 } r ? r : null, "the two .fsmccc files");
        Assert.IsTrue(filtered.All(row => row.Contains(".fsmccc", StringComparison.Ordinal)), string.Join(" | ", filtered));

        app.Invoke("LargeFilesFilterButton");

        app.WaitHidden("LargeFilesFilterButton");
        AppSession.WaitFor(() => app.RowTexts(AppSession.LargeFilesList) is { Count: 6 } r ? r : null, "all six files without the filter");
    }

    private static void OpenExtensions(AppSession app)
    {
        app.SelectTab("CategoriesTab");
        app.SelectTab("TypesExtensions");
        AppSession.WaitFor(() => app.RowTexts(AppSession.ExtensionsList) is { Count: 3 } r ? r : null, "three extensions");
    }

    /// <summary>.fsmaaa — 3 small files, .fsmccc — 2 medium, .fsmbbb — 1 large: count and size give different orders.</summary>
    private static TestFolder ExtensionsFolder()
    {
        var folder = TestFolder.InTemp();
        for (int i = 0; i < 3; i++)
        {
            folder.AddFile(TestFolder.NewName(".fsmaaa"), 10_000);
        }

        for (int i = 0; i < 2; i++)
        {
            folder.AddFile(TestFolder.NewName(".fsmccc"), 30_000);
        }

        folder.AddFile(TestFolder.NewName(".fsmbbb"), 200_000);
        return folder;
    }

    private static List<string> Extensions(AppSession app) => [.. app.RowTexts(AppSession.ExtensionsList).Select(row => row.Split(", ")[0])];
}
