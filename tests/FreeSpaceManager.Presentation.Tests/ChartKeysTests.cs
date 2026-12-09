using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

using static FreeSpaceManager.Presentation.Tests.ResultsTestHelpers;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>Right click, keys and double click on the sunburst (FR-VIZ-07, FR-VIZ-08, UX-06, UX-09).</summary>
[TestClass]
public sealed class ChartKeysTests
{
    private readonly FakeActions _fake = new();
    private readonly List<string> _announced = [];

    private async Task<ResultsViewModel> CreateAsync()
    {
        var r = new ResultsViewModel(Trees.Result(Tree()), new DisplayContext(new FakeStrings()), null, _fake.Services);
        await Task.WhenAll(r.ChartLoad, r.ContentLoad);
        r.Chart.Announced += (_, e) => _announced.Add(e.Text);
        return r;
    }

    /// <summary>Root: "data" ("huge.bin", folder "deep" with "d.bin" and five small files), "file.bin", five small files.</summary>
    private static FileTree Tree()
    {
        var tree = new FileTree(@"D:\Keys", NodeData.Directory());
        var data = tree.AddChild(tree.Root, "data", NodeData.Directory());
        tree.AddChild(data, "huge.bin", NodeData.File(100_000, 100_000));
        var deep = tree.AddChild(data, "deep", NodeData.Directory());
        tree.AddChild(deep, "d.bin", NodeData.File(50_000, 50_000));
        for (int i = 0; i < 5; i++)
        {
            tree.AddChild(deep, $"s{i}", NodeData.File(10, 10));
            tree.AddChild(tree.Root, $"r{i}", NodeData.File(10, 10));
        }

        tree.AddChild(tree.Root, "file.bin", NodeData.File(40_000, 40_000));
        tree.Complete(attributeHardLinks: false);
        return tree;
    }

    private static NodeId Node(ResultsViewModel r, string relative) => Trees.Find(r.Tree, relative);

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public async Task RightClickOnAFolder_SelectsItWithoutChangingTheFocus()
    {
        var r = await CreateAsync();
        r.ActivatePane(ActivePane.Content);

        Assert.IsTrue(r.Chart.SelectAt(IndexOf(r, "data")));

        Assert.AreEqual(r.Tree.Root, r.Focus);
        Assert.AreEqual(ActivePane.Chart, r.ActivePane);
        Assert.AreEqual(Node(r, "data"), r.Chart.SelectedNode);
        Assert.AreEqual(IndexOf(r, "data"), r.Chart.SelectedIndex);
        Assert.IsTrue(r.Actions.Selection.SequenceEqual([Node(r, "data")]));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public async Task RightClickOnTheCenter_TargetsTheFocus()
    {
        var r = await CreateAsync();
        r.Chart.SelectAt(IndexOf(r, "file.bin"));

        Assert.IsTrue(r.Chart.SelectAt(SunburstHitTest.Center));

        Assert.IsTrue(r.Chart.SelectedNode.IsNone);
        Assert.IsTrue(r.Actions.Selection.SequenceEqual([r.Tree.Root]));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-08")]
    public async Task RightClickOnSmallItemsOrOutside_HasNoMenu_SelectionKept()
    {
        var r = await CreateAsync();
        r.Chart.SelectAt(IndexOf(r, "file.bin"));

        Assert.IsFalse(r.Chart.SelectAt(SmallItemsOf(r, string.Empty)));
        Assert.IsFalse(r.Chart.SelectAt(SunburstHitTest.None));
        Assert.IsFalse(r.Chart.SelectAt(r.Chart.Layout.Count));

        Assert.IsTrue(r.Actions.Selection.SequenceEqual([Node(r, "file.bin")]));
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public async Task Arrows_WalkTheRingsAndBackToTheCenter()
    {
        var r = await CreateAsync();

        void Expect(ChartMove move, string? relative)
        {
            Assert.IsTrue(r.Chart.Move(move), $"{move} moves");
            var expected = relative is null ? NodeId.None : Node(r, relative);
            Assert.AreEqual(expected, r.Chart.SelectedNode, $"{move} → {relative ?? "center"}");
            Assert.IsTrue(r.Actions.Selection.SequenceEqual([relative is null ? r.Tree.Root : expected]));
        }

        Expect(ChartMove.Next, "data"); // nothing selected: the first segment of ring 1
        Expect(ChartMove.Next, "file.bin");
        Expect(ChartMove.Next, "data"); // wraps, "N small items" skipped
        Expect(ChartMove.Previous, "file.bin");
        Expect(ChartMove.Next, "data");
        Expect(ChartMove.Child, @"data\huge.bin");
        Expect(ChartMove.Next, @"data\deep");
        Expect(ChartMove.Child, @"data\deep\d.bin");
        Expect(ChartMove.Parent, @"data\deep");
        Expect(ChartMove.Parent, "data");
        Expect(ChartMove.Parent, null);

        Assert.AreEqual(ActivePane.Chart, r.ActivePane);
        Assert.AreEqual(r.Tree.Root, r.Focus, "arrows never change the focus");
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-07")]
    public async Task EveryMove_IsAnnounced_WithNameAndSize()
    {
        var r = await CreateAsync();
        var display = new DisplayContext(new FakeStrings());

        r.Chart.Move(ChartMove.Next);
        r.Chart.Move(ChartMove.Parent);

        Assert.AreSequenceEqual(
            [$"Chart_AnnouncementFormat(data|{display.Size(150_050)})", $@"Chart_AnnouncementFormat(D:\Keys|{display.Size(r.Chart.Layout.FocusSize)})"], // the root — by its path, as in the center
            _announced);
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public async Task ArrowThatCannotMove_ChangesAndAnnouncesNothing()
    {
        var r = await CreateAsync();
        r.Chart.SelectAt(IndexOf(r, "file.bin"));

        Assert.IsFalse(r.Chart.Move(ChartMove.Child), "a file has no children");
        Assert.IsTrue(r.Chart.Move(ChartMove.Parent), "ring 1 → the center");
        Assert.IsFalse(r.Chart.Move(ChartMove.Parent), "nothing above the center: Backspace goes up");

        Assert.IsTrue(r.Chart.SelectedNode.IsNone);
        Assert.AreEqual(r.Tree.Root, r.Focus);
        Assert.HasCount(2, _announced, "the right click and ↑ to the center only");
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-07")]
    public async Task MouseSelection_IsAnnounced_OnlyWhenItChanges()
    {
        var r = await CreateAsync();
        var display = new DisplayContext(new FakeStrings());

        r.Chart.ClickAt(IndexOf(r, "file.bin"));
        r.Chart.SelectAt(IndexOf(r, "file.bin")); // the same file: nothing new to say
        r.Chart.SelectAt(IndexOf(r, "data"));
        r.Chart.SelectAt(SunburstHitTest.Center);
        r.Chart.SelectAt(SunburstHitTest.Center);
        r.Chart.SelectAt(IndexOf(r, "file.bin"));
        r.ActivatePane(ActivePane.Content); // another pane clears the chart selection: not announced

        Assert.AreSequenceEqual(
            [
                $"Chart_AnnouncementFormat(file.bin|{display.Size(40_000)})",
                $"Chart_AnnouncementFormat(data|{display.Size(150_050)})",
                $@"Chart_AnnouncementFormat(D:\Keys|{display.Size(r.Chart.Layout.FocusSize)})",
                $"Chart_AnnouncementFormat(file.bin|{display.Size(40_000)})",
            ],
            _announced);
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public async Task EnterOnAFolder_MakesItTheFocus()
    {
        var r = await CreateAsync();
        r.Chart.SelectAt(IndexOf(r, "data"));

        await r.Chart.ActivateCommand.ExecuteAsync(parameter: null);
        await r.ChartLoad;

        Assert.AreEqual(Node(r, "data"), r.Focus);
        Assert.IsTrue(r.Chart.SelectedNode.IsNone, "the selection belonged to the previous picture");
        Assert.IsEmpty(_fake.Shell.Opened);
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public async Task EnterOnAFile_OpensIt_NothingSelected_DoesNothing()
    {
        var r = await CreateAsync();

        await r.Chart.ActivateCommand.ExecuteAsync(parameter: null);
        Assert.IsEmpty(_fake.Shell.Opened);

        r.Chart.SelectAt(IndexOf(r, "file.bin"));
        await r.Chart.ActivateCommand.ExecuteAsync(parameter: null);

        Assert.AreSequenceEqual([r.Tree.GetFullPath(Node(r, "file.bin"))], _fake.Shell.Opened);
        Assert.AreEqual(r.Tree.Root, r.Focus);
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public async Task ArrowWhileThePointerRestsOnTheChart_StatusBarShowsTheNewSelection()
    {
        var r = await CreateAsync();
        r.Chart.SelectAt(IndexOf(r, "data"));
        r.Chart.HoverAt(IndexOf(r, "data"));
        Assert.AreEqual("Status_UnderCursor", r.StatusDetail.Label, "precondition: the status bar follows the pointer");

        Assert.IsTrue(r.Chart.Move(ChartMove.Next));

        Assert.AreEqual("Status_Selected", r.StatusDetail.Label);
        Assert.EndsWith(@"\file.bin", r.StatusDetail.Name);
        Assert.AreEqual(SunburstHitTest.None, r.Chart.HoveredIndex);
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public async Task EnterWhileAFileIsStillOpening_EntersAFolder_DoesNotReopenTheFile()
    {
        var r = await CreateAsync();
        _fake.Shell.PendingOpen = new();
        r.Chart.SelectAt(IndexOf(r, "file.bin"));

        var first = r.Chart.ActivateCommand.ExecuteAsync(parameter: null);
        await r.Chart.ActivateCommand.ExecuteAsync(parameter: null); // a held Enter
        Assert.HasCount(1, _fake.Shell.Opened);

        r.Chart.SelectAt(IndexOf(r, "data"));
        Assert.IsTrue(r.Chart.ActivateCommand.CanExecute(parameter: null));
        await r.Chart.ActivateCommand.ExecuteAsync(parameter: null);
        Assert.AreEqual(Node(r, "data"), r.Focus);

        _fake.Shell.PendingOpen.SetResult(FreeSpaceManager.Core.Shell.ShellOutcome.Success);
        await first;
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-06")]
    public async Task DoubleClickOnAFile_OpensIt()
    {
        var r = await CreateAsync();
        int file = IndexOf(r, "file.bin");

        r.Chart.ClickAt(file); // the first click of a double click
        Assert.IsTrue(r.Chart.DoubleClickAt(file));
        await r.Chart.ActivateCommand.ExecutionTask!;

        Assert.AreSequenceEqual([r.Tree.GetFullPath(Node(r, "file.bin"))], _fake.Shell.Opened);
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-06")]
    public async Task DoubleClickOnAFolderOrAnUnselectedFile_OpensNothing()
    {
        var r = await CreateAsync();

        Assert.IsFalse(r.Chart.DoubleClickAt(IndexOf(r, "file.bin")), "not selected by a first click");
        r.Chart.SelectAt(IndexOf(r, "data"));
        Assert.IsFalse(r.Chart.DoubleClickAt(IndexOf(r, "data")), "a folder zooms on its first click");
        Assert.IsFalse(r.Chart.DoubleClickAt(SunburstHitTest.Center));

        Assert.IsEmpty(_fake.Shell.Opened);
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-09")]
    public async Task KeysWhileTheNewFocusLayoutIsBuilding_AreIgnored()
    {
        var r = await CreateAsync();

        r.NavigateTo(Node(r, "data")); // the new layout is built in the background
        bool ignored = !r.Chart.Move(ChartMove.Next) && !r.Chart.SelectAt(IndexOf(r, "file.bin"));
        if (r.Chart.Layout.Focus != r.Tree.Root)
        {
            Assert.Inconclusive("the background build finished before the check");
        }

        Assert.IsTrue(ignored, "keys on the previous picture");
        Assert.IsTrue(r.Chart.SelectedNode.IsNone);
        Assert.IsEmpty(_announced);
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-06")]
    public async Task KeyboardFocusOnTheChart_MakesItTheActivePane()
    {
        var r = await CreateAsync();
        r.ActivatePane(ActivePane.Content);

        r.ActivatePane(ActivePane.Chart); // what SelectionBehaviors does on GotFocus

        Assert.AreEqual(ActivePane.Chart, r.ActivePane);
        Assert.IsTrue(r.Actions.Selection.SequenceEqual([r.Tree.Root]));
    }
}
