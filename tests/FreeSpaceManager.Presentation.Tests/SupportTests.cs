using System.Collections.Specialized;

using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

namespace FreeSpaceManager.Presentation.Tests;

[TestClass]
public sealed class SupportTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-INT-01")]
    public void CommandLine_Parse()
    {
        Assert.IsNull(CommandLine.Parse([]).Path);
        var c = CommandLine.Parse(["", "--unregister-shell", @"D:\A", @"E:\B"]);
        Assert.AreEqual(@"D:\A", c.Path);
        CollectionAssert.AreEqual(new[] { "--unregister-shell" }, c.IgnoredOptions.ToArray());
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-PERF-04")]
    public void LatestValueProgress_CoalescesToOneQueuedItem_AppliesLatest()
    {
        var dispatcher = new QueuedDispatcher();
        var applied = new List<string>();
        var progress = new LatestValueProgress<string>(dispatcher, applied.Add);

        progress.Report("a");
        progress.Report("b");
        progress.Report("c");
        Assert.AreEqual(1, dispatcher.Count);
        dispatcher.RunAll();
        CollectionAssert.AreEqual(new[] { "c" }, applied);

        progress.Report("d");
        progress.Stop();
        dispatcher.RunAll();
        CollectionAssert.AreEqual(new[] { "c" }, applied);
        Assert.IsTrue(progress.Stopped);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-PERF-04")]
    public void LatestValueProgress_DispatcherRejects_RetriesOnNextReport()
    {
        var dispatcher = new QueuedDispatcher { Accept = false };
        var applied = new List<string>();
        var progress = new LatestValueProgress<string>(dispatcher, applied.Add);
        progress.Report("a");
        dispatcher.Accept = true;
        progress.Report("b");
        dispatcher.RunAll();
        CollectionAssert.AreEqual(new[] { "b" }, applied);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-03")]
    public void Progress_FormatsCountersAndMiddleEllipsis()
    {
        var vm = new ScanProgressViewModel(new DisplayContext(new FakeStrings()));
        vm.Reset(@"C:\");
        Assert.AreEqual(@"C:\", vm.TargetPath);
        Assert.AreEqual("0", vm.FilesText);
        Assert.AreEqual("Progress_Scanning", vm.StageText);

        string longPath = @"C:\" + string.Join('\\', Enumerable.Repeat("segment", 30));
        vm.Apply(new ScanProgress(1_234_567, 8_901, 0, 5L << 30, longPath, TimeSpan.FromSeconds(83)));
        Assert.AreEqual("1,234,567", vm.FilesText);
        Assert.AreEqual("8,901", vm.DirectoriesText);
        Assert.AreEqual("5.00 GB", vm.SizeText);
        Assert.AreEqual("1:23", vm.ElapsedText);
        Assert.AreEqual(longPath, vm.CurrentPathFull);
        Assert.AreEqual(ScanProgressViewModel.CurrentPathMaxChars, vm.CurrentPathText.Length);

        vm.MarkFinishing();
        Assert.AreEqual("Progress_Finishing", vm.StageText);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-01")]
    [DataRow(NodeTraits.Directory, NodeVisuals.FolderGlyph)]
    [DataRow(NodeTraits.Directory | NodeTraits.Incomplete, NodeVisuals.LockGlyph)]
    [DataRow(NodeTraits.Directory | NodeTraits.LinkNotFollowed | NodeTraits.Reparse, NodeVisuals.LinkGlyph)]
    [DataRow(NodeTraits.Directory | NodeTraits.Cloud, NodeVisuals.FolderGlyph)]
    [DataRow(NodeTraits.Directory | NodeTraits.Cloud | NodeTraits.CloudNotLoaded, NodeVisuals.CloudGlyph)]
    [DataRow(NodeTraits.Cloud, NodeVisuals.CloudGlyph)]
    [DataRow(NodeTraits.HardLinkDup, NodeVisuals.LinkGlyph)]
    [DataRow(NodeTraits.Virtual, NodeVisuals.InfoGlyph)]
    [DataRow(NodeTraits.None, NodeVisuals.FileGlyph)]
    public void Glyphs(NodeTraits flags, string glyph)
    {
        Assert.AreEqual(glyph, NodeVisuals.Glyph(flags));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-01")]
    [DataRow(NodeTraits.Directory | NodeTraits.LinkNotFollowed, "Node_LinkHint")]
    [DataRow(NodeTraits.Directory | NodeTraits.CloudNotLoaded, "Node_CloudNotLoadedHint")]
    [DataRow(NodeTraits.HardLinkDup, "Node_HardLinkHint")]
    [DataRow(NodeTraits.None, "")]
    public void Hints(NodeTraits flags, string hint)
    {
        Assert.AreEqual(hint, NodeVisuals.Hint(flags, new FakeStrings()));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-05")]
    [DataRow(2, "Win32_NotFound")]
    [DataRow(3, "Win32_NotFound")]
    [DataRow(32, "Win32_SharingViolation")]
    [DataRow(21, "Win32_NotReady")]
    [DataRow(53, "Win32_NetworkPath")]
    [DataRow(67, "Win32_NetworkPath")]
    [DataRow(267, "Win32_NotDirectory")]
    public void Win32Messages(int code, string key)
    {
        Assert.AreEqual(key, ErrorMessages.ForWin32(code, new FakeStrings()));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    public void PathErrorMessages_AllCovered()
    {
        var s = new FakeStrings();
        foreach (var e in Enum.GetValues<Core.Paths.PathInputError>())
        {
            Assert.IsFalse(string.IsNullOrEmpty(ErrorMessages.ForPathInput(e, s)));
        }

        Assert.AreEqual("PathError_Scheme", ErrorMessages.ForPathInput(Core.Paths.PathInputError.UnsupportedScheme, s));
        Assert.AreEqual("PathError_InvalidChars", ErrorMessages.ForPathInput(Core.Paths.PathInputError.InvalidCharacters, s));
        Assert.AreEqual("PathError_Unsupported", ErrorMessages.ForPathInput(Core.Paths.PathInputError.Unsupported, s));
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-PERF-04")]
    public void RangeCollection_SmallBatchesPerItem_LargeBatchesReset()
    {
        var c = new RangeObservableCollection<int>();
        var actions = new List<NotifyCollectionChangedAction>();
        c.CollectionChanged += (_, e) => actions.Add(e.Action);

        c.InsertRange(0, [1, 2, 3]);
        Assert.HasCount(3, actions);
        Assert.IsTrue(actions.All(a => a == NotifyCollectionChangedAction.Add));

        actions.Clear();
        c.InsertRange(1, Enumerable.Range(100, 100).ToArray());
        CollectionAssert.AreEqual(new[] { NotifyCollectionChangedAction.Reset }, actions);
        Assert.HasCount(103, c);
        Assert.AreEqual(100, c[1]);
        Assert.AreEqual(2, c[101]);

        actions.Clear();
        c.RemoveRange(1, 100);
        CollectionAssert.AreEqual(new[] { NotifyCollectionChangedAction.Reset }, actions);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, c);

        actions.Clear();
        c.RemoveRange(0, 2);
        Assert.HasCount(2, actions);

        actions.Clear();
        c.ReplaceAll([7, 8]);
        CollectionAssert.AreEqual(new[] { NotifyCollectionChangedAction.Reset }, actions);
        CollectionAssert.AreEqual(new[] { 7, 8 }, c);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => c.RemoveRange(0, -1));
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-L10N-01")]
    public void DisplayContext_UsesSuffixesFromResources()
    {
        var d = new DisplayContext(new FakeStrings());
        Assert.AreEqual("2.00 KB", d.Size(2048));
        Assert.AreEqual("1,000", d.Count(1000));
    }
}
