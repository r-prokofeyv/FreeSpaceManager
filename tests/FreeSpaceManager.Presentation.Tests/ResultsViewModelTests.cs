using System.Collections.Specialized;

using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

namespace FreeSpaceManager.Presentation.Tests;

[TestClass]
public sealed class ResultsViewModelTests
{
    public TestContext TestContext { get; set; } = null!;

    private static ResultsViewModel Create(FileTree? tree = null) =>
        new(Trees.Result(tree ?? Trees.Sample()), new DisplayContext(new FakeStrings()));

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-05")]
    public void Tree_RootExpanded_OnlyFolders_BySizeDescending()
    {
        var r = Create();
        var rows = r.FolderTree.Rows;
        CollectionAssert.AreEqual(new[] { @"D:\Work", "big", "small", "empty" }, rows.Select(x => x.Name).ToArray());
        Assert.IsTrue(rows[0].IsExpanded);
        Assert.AreEqual(0, rows[0].Indent);
        Assert.AreEqual(TreeRowViewModel.IndentStep, rows[1].Indent);
        Assert.IsTrue(rows[1].HasChildren);
        Assert.IsFalse(rows[2].HasChildren, "small has only a file");
        Assert.AreEqual(string.Empty, rows[2].ChevronGlyph);
        Assert.AreEqual("\uE76C", rows[1].ChevronGlyph);
        Assert.AreEqual(0.7, rows[1].Fraction, 1e-9); // 700 of 1000
        Assert.AreEqual("700 B", rows[1].SizeText);
        Assert.AreSame(rows[0], r.FolderTree.SelectedRow);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-05")]
    public void Tree_ExpandCollapse_Lazy()
    {
        var r = Create();
        var big = r.FolderTree.Rows[1];
        big.Toggle();
        CollectionAssert.AreEqual(new[] { @"D:\Work", "big", "sub", "small", "empty" }, r.FolderTree.Rows.Select(x => x.Name).ToArray());
        Assert.AreEqual("\uE70D", big.ChevronGlyph);
        Assert.AreEqual(2, r.FolderTree.Rows[2].Depth);

        big.Toggle();
        Assert.HasCount(4, r.FolderTree.Rows);
        Assert.IsFalse(big.IsExpanded);

        r.FolderTree.Collapse(big); // already collapsed
        r.FolderTree.Expand(r.FolderTree.Rows[2]); // nothing to expand
        Assert.HasCount(4, r.FolderTree.Rows);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-05")]
    public void Tree_SelectRow_SetsFocus_AndContent()
    {
        var r = Create();
        r.FolderTree.SelectedRow = r.FolderTree.Rows[1];
        Assert.AreEqual(Trees.Find(r.Tree, "big"), r.Focus);
        CollectionAssert.AreEqual(new[] { @"D:\Work", "big" }, r.Breadcrumbs.Select(b => b.Name).ToArray());
        Assert.IsTrue(r.CanGoUp);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-05")]
    public void Tree_CollapseWithSelectionInside_SelectsCollapsedFolder()
    {
        var r = Create();
        r.NavigateTo(Trees.Find(r.Tree, @"big\sub"));
        var big = r.FolderTree.Rows[1];
        Assert.IsTrue(big.IsExpanded);

        r.FolderTree.Collapse(big);
        Assert.AreSame(big, r.FolderTree.SelectedRow);
        Assert.AreEqual(big.Id, r.Focus);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-PERF-04")]
    public void Tree_WideFolder_ExpandsWithSingleReset_SelectionKept()
    {
        var r = Create(Trees.Wide(5000));
        var many = r.FolderTree.Rows[1];
        r.FolderTree.SelectedRow = many;
        int events = 0;
        NotifyCollectionChangedAction? last = null;
        r.FolderTree.Rows.CollectionChanged += (_, e) =>
        {
            events++;
            last = e.Action;
        };

        many.Toggle();
        Assert.AreEqual(1, events);
        Assert.AreEqual(NotifyCollectionChangedAction.Reset, last);
        Assert.HasCount(5002, r.FolderTree.Rows);
        Assert.AreSame(many, r.FolderTree.SelectedRow);
        Assert.AreEqual("d04999", r.FolderTree.Rows[2].Name, "largest first");

        many.Toggle();
        Assert.AreEqual(2, events);
        Assert.HasCount(2, r.FolderTree.Rows);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-01")]
    public async Task Content_DefaultSizeDescending_WithColumns()
    {
        var r = Create();
        await r.ContentLoad;
        var items = r.Content.Items;
        CollectionAssert.AreEqual(new[] { "big", "z.txt", "small", "empty" }, items.Select(x => x.Name).ToArray());
        var big = items[0];
        Assert.IsTrue(big.IsDirectory);
        Assert.AreEqual("700 B", big.SizeText);
        Assert.AreEqual("70.0%", big.PercentText);
        Assert.AreEqual(0.7, big.Fraction, 1e-9);
        Assert.AreEqual("Focus_FilesFormat(2)", big.FilesText);
        Assert.AreEqual(NodeVisuals.FolderGlyph, big.Glyph);
        var z = items[1];
        Assert.AreEqual(string.Empty, z.FilesText);
        Assert.AreEqual("1/1/2024", z.ModifiedText);
        Assert.AreEqual(NodeVisuals.FileGlyph, z.Glyph);
        Assert.AreEqual("z.txt", z.ToolTip);
        Assert.AreEqual("0.0%", items[3].PercentText);
        Assert.AreEqual("\uE70D", r.Content.SizeSortGlyph);
        Assert.AreEqual(string.Empty, r.Content.NameSortGlyph);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-01")]
    public async Task Content_SortByAnyColumn_ToggleDirection()
    {
        var r = Create();
        await r.ContentLoad;
        var c = r.Content;

        await c.SortByAsync(ContentSortColumn.Name);
        CollectionAssert.AreEqual(new[] { "big", "empty", "small", "z.txt" }, c.Items.Select(x => x.Name).ToArray());
        Assert.AreEqual("\uE70E", c.NameSortGlyph);

        await c.SortByAsync(ContentSortColumn.Name);
        CollectionAssert.AreEqual(new[] { "z.txt", "small", "empty", "big" }, c.Items.Select(x => x.Name).ToArray());

        await c.SortByAsync(ContentSortColumn.Files);
        CollectionAssert.AreEqual(new[] { "big", "small", "empty", "z.txt" }, c.Items.Select(x => x.Name).ToArray());
        Assert.AreEqual("\uE70D", c.FilesSortGlyph);

        await c.SortByAsync(ContentSortColumn.Modified);
        Assert.AreEqual("z.txt", c.Items[0].Name, "files have dates, test directories have none (0)");
        Assert.AreEqual("\uE70D", c.ModifiedSortGlyph);

        await c.SortByAsync(ContentSortColumn.Size);
        await c.SortByAsync(ContentSortColumn.Size);
        CollectionAssert.AreEqual(new[] { "empty", "small", "z.txt", "big" }, c.Items.Select(x => x.Name).ToArray());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-01")]
    public async Task Content_ActivateFolder_Navigates_FileDoesNothing()
    {
        var r = Create();
        await r.ContentLoad;
        var big = r.Content.Items.First(i => i.Name == "big");
        var file = r.Content.Items.First(i => i.Name == "z.txt");

        r.Content.Activate(file);
        Assert.AreEqual(r.Tree.Root, r.Focus);

        r.Content.SelectedItem = big;
        r.Content.ActivateSelected();
        Assert.AreEqual(big.Id, r.Focus);
        Assert.AreSame(r.FolderTree.Rows[1], r.FolderTree.SelectedRow, "tree follows focus");
        await r.ContentLoad;
        CollectionAssert.AreEqual(new[] { "a.bin", "sub" }, r.Content.Items.Select(x => x.Name).ToArray());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-05")]
    public void NavigateDeep_RevealsAncestors_Breadcrumbs_GoUp()
    {
        var r = Create();
        var sub = Trees.Find(r.Tree, @"big\sub");
        r.NavigateTo(sub);

        Assert.AreEqual(sub, r.Focus);
        Assert.AreEqual("sub", r.FolderTree.SelectedRow!.Name);
        CollectionAssert.AreEqual(new[] { @"D:\Work", "big", "sub" }, r.Breadcrumbs.Select(b => b.ToString()).ToArray());

        r.NavigateToBreadcrumb(0);
        Assert.AreEqual(r.Tree.Root, r.Focus);
        Assert.IsFalse(r.CanGoUp);
        r.GoUp(); // at the root: nothing
        Assert.AreEqual(r.Tree.Root, r.Focus);

        r.NavigateTo(sub);
        r.GoUp();
        Assert.AreEqual(Trees.Find(r.Tree, "big"), r.Focus);
        r.NavigateToBreadcrumb(99);
        Assert.AreEqual(Trees.Find(r.Tree, "big"), r.Focus);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public void Navigate_ToFileOrInvalidNode_Ignored()
    {
        var r = Create();
        r.NavigateTo(Trees.Find(r.Tree, "z.txt"));
        r.NavigateTo(new NodeId(999, 0));
        r.NavigateTo(NodeId.None);
        Assert.AreEqual(r.Tree.Root, r.Focus);
        Assert.IsNull(r.FolderTree.Reveal(new NodeId(999, 0)));
        Assert.IsNull(r.FolderTree.Reveal(Trees.Find(r.Tree, "z.txt")));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public async Task Content_StaleResultDiscarded_WhenModelVersionChanges()
    {
        var tree = Trees.Sample();
        using var gate = new ManualResetEventSlim(initialState: true);
        // The row build asks for the focus size before it reads the children, so a closed gate holds it there.
        SizeModeSelector size = (in NodeInfo info) =>
        {
            gate.Wait(TestContext.CancellationToken);
            return info.Allocated;
        };
        var content = new ContentListViewModel(tree, new DisplayContext(new FakeStrings()), size, _ => { });
        await content.LoadAsync(tree.Root);
        var before = content.Items;

        gate.Reset();
        var load = content.LoadAsync(Trees.Find(tree, "big"));
        // Without a UI thread the result is applied on the pool as soon as the build ends: it must not end before the mutation.
        tree.SortChildren(SizeMode.Logical);
        gate.Set();
        await load;

        Assert.AreSame(before, content.Items);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public async Task Content_InvalidFocus_Empty()
    {
        var r = Create();
        await r.Content.LoadAsync(new NodeId(500, 0));
        Assert.IsEmpty(r.Content.Items);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public async Task Unaccounted_ShownInContent_NotInTree()
    {
        var tree = Trees.Sample(@"D:\");
        tree.SetUnaccounted(5000);
        var r = Create(tree);
        await r.ContentLoad;

        var first = r.Content.Items[0];
        Assert.AreEqual("Node_Unaccounted", first.Name);
        Assert.AreEqual(NodeVisuals.InfoGlyph, first.Glyph);
        Assert.AreEqual("Node_Unaccounted" + Environment.NewLine + "Node_UnaccountedHint", first.ToolTip);
        Assert.AreEqual(string.Empty, first.FilesText);
        Assert.IsFalse(first.IsDirectory);
        Assert.IsFalse(r.FolderTree.Rows.Any(x => x.Name == "Node_Unaccounted"));
        r.Content.Activate(first);
        Assert.AreEqual(r.Tree.Root, r.Focus);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-05")]
    public void IncompleteFolder_LockGlyphAndHint()
    {
        var tree = new FileTree(@"C:\", NodeData.Directory());
        tree.AddChild(tree.Root, "System Volume Information", NodeData.Directory(NodeTraits.Incomplete));
        tree.Complete(false);
        var r = Create(tree);
        var row = r.FolderTree.Rows.Single(x => x.Name == "System Volume Information");
        Assert.AreEqual(NodeVisuals.LockGlyph, row.Glyph);
        Assert.AreEqual("Node_IncompleteHint", row.Hint);
        Assert.Contains("Node_IncompleteHint", row.ToolTip);
        Assert.AreEqual(0, row.Fraction);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-03")]
    public void StatusText_FilesSizeElapsed()
    {
        var r = Create();
        Assert.AreEqual("Status_ScanFormat(4|0.98 KB|0:24)", r.StatusText);
        Assert.IsFalse(r.HasErrors);
        Assert.IsFalse(r.IsAccessErrorsBarOpen);
        Assert.IsFalse(r.Cancelled);
    }
}
