namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// The "Large files" (I4.1, FR-LIST-02) and "Extensions" (I4.3, FR-LIST-04) tabs as the user works with them: menu,
/// double click, header sorting, click → files with a chip. Everything lives in <c>%TEMP%\FsmCheck-&lt;GUID&gt;</c>.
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
        StringAssert.StartsWith(rows[0], large, "the larger file, from a subfolder, comes first");
        StringAssert.StartsWith(rows[1], small);

        app.RightClick(large, AppSession.LargeFilesList);
        var enabled = app.MenuItemsEnabled(LargeFilesMenu);
        app.CloseMenu();

        CollectionAssert.AreEqual(LargeFilesMenu.Select(_ => true).ToList(), enabled.Values.ToList(), string.Join(", ", enabled));
        Assert.AreEqual(large, app.CardTitle, "the menu acts on the clicked row");
    }

    /// <summary>I4.1: "Delete" from the menu of "Large files" sends the file to the Recycle Bin; the row leaves the list.</summary>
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

    /// <summary>I4.3: a header click sorts (numbers — descending first, again — ascending; text — ascending).</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    public void Extensions_HeaderClickSorts()
    {
        AppSession.RequireUiTests();
        using var folder = ExtensionsFolder();
        using var app = AppSession.Scan(folder.LocalPath);
        app.SelectTab("ExtensionsTab");
        AppSession.WaitFor(() => app.RowTexts(AppSession.ExtensionsList) is { Count: 3 } r ? r : null, "three extensions");
        const int Extension = 0, Size = 2, Count = 3; // columns: extension, category, size, count, average

        app.ClickHeader(AppSession.ExtensionsList, Count);
        CollectionAssert.AreEqual(new[] { ".fsmaaa", ".fsmccc", ".fsmbbb" }, Extensions(app), "count, descending");

        app.ClickHeader(AppSession.ExtensionsList, Count);
        CollectionAssert.AreEqual(new[] { ".fsmbbb", ".fsmccc", ".fsmaaa" }, Extensions(app), "count, ascending");

        app.ClickHeader(AppSession.ExtensionsList, Size);
        CollectionAssert.AreEqual(new[] { ".fsmbbb", ".fsmccc", ".fsmaaa" }, Extensions(app), "size, descending");

        app.ClickHeader(AppSession.ExtensionsList, Extension);
        CollectionAssert.AreEqual(new[] { ".fsmaaa", ".fsmbbb", ".fsmccc" }, Extensions(app), "extension, ascending");
    }

    /// <summary>I4.3: a row click shows "Large files" of that extension with a chip; the chip click removes the filter.</summary>
    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-04")]
    [TestProperty("Requirement", "FR-LIST-02")]
    public void Extensions_RowClick_ShowsItsFilesWithChip()
    {
        AppSession.RequireUiTests();
        using var folder = ExtensionsFolder();
        using var app = AppSession.Scan(folder.LocalPath);
        app.SelectTab("ExtensionsTab");
        AppSession.WaitFor(() => app.RowTexts(AppSession.ExtensionsList) is { Count: 3 } r ? r : null, "three extensions");

        app.Click(".fsmccc", AppSession.ExtensionsList);

        app.WaitShown("LargeFilesFilterButton", TimeSpan.FromSeconds(10));
        StringAssert.Contains(app.Texts("LargeFilesFilterButton"), ".fsmccc", "the chip names the extension");
        var filtered = AppSession.WaitFor(() => app.RowTexts(AppSession.LargeFilesList) is { Count: 2 } r ? r : null, "the two .fsmccc files");
        Assert.IsTrue(filtered.All(row => row.Contains(".fsmccc", StringComparison.Ordinal)), string.Join(" | ", filtered));

        app.Invoke("LargeFilesFilterButton");

        app.WaitHidden("LargeFilesFilterButton");
        AppSession.WaitFor(() => app.RowTexts(AppSession.LargeFilesList) is { Count: 6 } r ? r : null, "all six files without the filter");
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
