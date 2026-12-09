using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

namespace FreeSpaceManager.Presentation.Tests;

[TestClass]
public sealed class MainViewModelTests
{
    private readonly FakeScanner _scanner = new();
    private readonly FakeVolumeService _volumes = new();
    private readonly FakePicker _picker = new();
    private readonly FakeCompactor _compactor = new();
    private readonly FakeLog _log = new();

    private MainViewModel Create() =>
        new(new ScanServices(_scanner, _volumes, _compactor, _log), new InlineDispatcher(), new FakeStrings(), _picker, new FakeActions().Services);

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    public async Task Scan_ValidFolder_ShowsResults_AndCompactsMemory()
    {
        using var vm = Create();
        Assert.IsTrue(vm.IsStart);
        int finished = 0;
        vm.ScanFinished += (_, _) => finished++;

        await vm.ScanPathAsync("\"D:\\Work\\\"");

        Assert.AreEqual(AppScreen.Results, vm.Screen);
        Assert.IsTrue(vm.IsResults);
        Assert.AreEqual(@"D:\Work", _scanner.Targets.Single());
        Assert.IsNotNull(vm.Results);
        Assert.AreEqual(@"D:\Work", vm.Results.RootPath);
        Assert.AreEqual(1, _compactor.Calls);
        Assert.AreEqual(1, finished);
        Assert.IsFalse(_scanner.LastOptions!.CountHardLinks, "ADR-007: hard links off by default");
        Assert.IsTrue(vm.CanRescan);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    [DataRow("relative\\path", "PathError_Relative")]
    [DataRow("shell:Downloads", "PathError_Shell")]
    [DataRow("file:///C:/x", "PathError_FileUri")]
    [DataRow("   ", "PathError_Empty")]
    public async Task Scan_InvalidPath_ShowsInfoBar_NoScan(string input, string expectedKey)
    {
        using var vm = Create();
        await vm.ScanPathAsync(input);

        Assert.AreEqual(AppScreen.Start, vm.Screen);
        Assert.AreEqual(expectedKey, vm.Start.ErrorMessage);
        Assert.IsTrue(vm.Start.HasError);
        Assert.IsEmpty(_scanner.Targets);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    public async Task Scan_RootInaccessible_ReturnsToStartWithError()
    {
        _scanner.Handler = (t, _, _) => Task.FromResult(Trees.Result(new FileTree(t.Path), rootAccessible: false, errors: [new ScanError(t.Path, 3)]));
        using var vm = Create();
        await vm.ScanPathAsync(@"D:\Missing");

        Assert.AreEqual(AppScreen.Start, vm.Screen);
        Assert.AreEqual(@"ScanError_RootFormat(D:\Missing|Win32_NotFound)", vm.Start.ErrorMessage);
        Assert.IsNull(vm.Results);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-01")]
    public async Task Scan_ScannerThrows_ReturnsToStart_NoCrash()
    {
        _scanner.Handler = (_, _, _) => throw new IOException("boom");
        using var vm = Create();
        await vm.ScanPathAsync(@"D:\Work");

        Assert.AreEqual(AppScreen.Start, vm.Screen);
        Assert.AreEqual("ScanError_Failed(boom)", vm.Start.ErrorMessage);
        Assert.Contains("failed boom", _log.Entries);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-03")]
    public async Task Cancel_ShowsPartialResult_WithCancelledBar()
    {
        var started = new TaskCompletionSource();
        _scanner.Handler = async (t, progress, ct) =>
        {
            progress?.Report(new ScanProgress(10, 2, 100, 200, @"D:\Work\big", TimeSpan.FromSeconds(1)));
            started.SetResult();
            await Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => { }, TaskScheduler.Default);
            return Trees.Result(Trees.Sample(t.Path), cancelled: true);
        };
        using var vm = Create();
        var scan = vm.ScanPathAsync(@"D:\Work");
        await started.Task;

        Assert.AreEqual(AppScreen.Scanning, vm.Screen);
        Assert.AreEqual("10", vm.Progress.FilesText);
        Assert.AreEqual(@"D:\Work\big", vm.Progress.CurrentPathText);
        Assert.IsTrue(vm.Progress.CanCancel);
        Assert.IsFalse(vm.CanRescan);

        vm.CancelScan();
        Assert.IsTrue(vm.Progress.IsCancelling);
        Assert.AreEqual("Progress_Cancelling", vm.Progress.StageText);
        await scan;

        Assert.AreEqual(AppScreen.Results, vm.Screen);
        Assert.IsTrue(vm.Results!.Cancelled);
        Assert.IsTrue(vm.Results.IsCancelledBarOpen);
        Assert.IsTrue(vm.Results.Tree.UnaccountedNode.IsNone, "partial scan: no unaccounted node");
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-03")]
    public async Task ScanWhileScanning_IsIgnored()
    {
        var release = new TaskCompletionSource();
        _scanner.Handler = async (t, _, _) =>
        {
            await release.Task;
            return Trees.Result(Trees.Sample(t.Path));
        };
        using var vm = Create();
        var first = vm.ScanPathAsync(@"D:\Work");
        await vm.ScanPathAsync(@"E:\Other");
        await vm.BrowseFolderAsync();
        release.SetResult();
        await first;

        Assert.AreEqual(@"D:\Work", _scanner.Targets.Single());
        Assert.AreEqual(0, _picker.Calls);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public async Task VolumeRoot_AddsUnaccountedNode()
    {
        // Sample: "On disk" 1000 B; used on the volume 1500 → unaccounted 500.
        _volumes.Infos[@"D:\"] = _ => Task.FromResult(FakeVolumeService.Ready(@"D:\", total: 10_000, free: 8_500));
        using var vm = Create();
        await vm.ScanPathAsync("D:");

        var tree = vm.Results!.Tree;
        Assert.IsFalse(tree.UnaccountedNode.IsNone);
        Assert.AreEqual(500, tree.GetInfo(tree.UnaccountedNode).Allocated);
        Assert.Contains(@"started D:\ root=True", _log.Entries);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public async Task VolumeRoot_NonPositiveDifference_NoNode_WarningLogged()
    {
        _volumes.Infos[@"D:\"] = _ => Task.FromResult(FakeVolumeService.Ready(@"D:\", total: 10_000, free: 9_200));
        using var vm = Create();
        await vm.ScanPathAsync(@"D:\");

        Assert.IsTrue(vm.Results!.Tree.UnaccountedNode.IsNone);
        Assert.Contains("unaccounted-not-shown -200", _log.Entries);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public async Task VolumeRoot_VolumeInfoUnavailable_NoNode_Logged()
    {
        _volumes.Infos[@"D:\"] = _ => Task.FromResult(VolumeInfo.Unavailable(@"D:\", VolumeStatus.Timeout, 0));
        using var vm = Create();
        await vm.ScanPathAsync(@"D:\");

        Assert.IsTrue(vm.Results!.Tree.UnaccountedNode.IsNone);
        Assert.Contains(@"unaccounted-skipped D:\ 2", _log.Entries);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public async Task Folder_NotVolumeRoot_NoUnaccountedNode_ButItsVolumeSpace()
    {
        _volumes.Infos[@"D:\"] = _ => Task.FromResult(FakeVolumeService.Ready(@"D:\", total: 1000, free: 300));
        using var vm = Create();
        await vm.ScanPathAsync(@"D:\Work");
        Assert.IsTrue(vm.Results!.Tree.UnaccountedNode.IsNone);
        Assert.IsTrue(vm.Results.HasVolumeSpace); // the chart footer (UX-02)
        Assert.AreEqual(1, _volumes.InfoCalls);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    public async Task Unc_Scanned_WithoutUnaccounted()
    {
        using var vm = Create();
        await vm.ScanPathAsync(@"\\server\share\dir\");
        Assert.AreEqual(@"\\server\share\dir", _scanner.Targets.Single());
        Assert.Contains(@"started \\server\share\dir root=False", _log.Entries);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-05")]
    public async Task AccessErrors_StatusBarCountAndList_NoInfoBar()
    {
        _scanner.Handler = (t, _, _) => Task.FromResult(Trees.Result(
            Trees.Sample(t.Path),
            errors: [new ScanError(@"D:\Work\System Volume Information", 5), new ScanError(@"D:\Work\x", 1234)]));
        using var vm = Create();
        await vm.ScanPathAsync(@"D:\Work");

        var r = vm.Results!;
        Assert.IsTrue(r.HasErrors);
        Assert.AreEqual("Results_InaccessibleFormat(2)", r.ErrorsStatusText);
        Assert.HasCount(2, r.ErrorItems);
        Assert.AreEqual("Win32_AccessDenied", r.ErrorItems[0].Message);
        Assert.AreEqual("Win32_OtherFormat(1234)", r.ErrorItems[1].Message);
        Assert.IsFalse(r.ErrorListTruncated);
        Assert.IsFalse(r.IsCancelledBarOpen);
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-02")]
    public async Task WindowTitle_IsTheProgramName_WithAndWithoutAResult()
    {
        using var vm = Create();
        Assert.AreEqual("AppDisplayName", vm.WindowTitle);

        await vm.ScanPathAsync(@"D:\Work");
        Assert.AreEqual("AppDisplayName", vm.WindowTitle);
    }

    [TestMethod]
    [TestProperty("Requirement", "UX-02")]
    public async Task BreadcrumbAboveTheScanRoot_AnalyzesThatFolder()
    {
        using var vm = Create();
        await vm.ScanPathAsync(@"D:\Work\Sub");
        var first = vm.Results!;
        Assert.AreSequenceEqual(["D:", "Work", "Sub"], first.Breadcrumbs.Select(b => b.Name));

        first.NavigateToBreadcrumb(1);
        await first.LastBreadcrumbScan;

        Assert.AreEqual(@"D:\Work", vm.Results!.RootPath);
        Assert.AreSequenceEqual(["D:", "Work"], vm.Results.Breadcrumbs.Select(b => b.Name));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-INT-01")]
    public async Task Initialize_CommandLinePath_StartsScan_IgnoresOptions()
    {
        _volumes.Kinds[@"C:\"] = DriveKind.Fixed;
        using var vm = Create();
        await vm.InitializeAsync(CommandLine.Parse(["C:\"", "--register-shell"]));

        Assert.AreEqual(@"C:\", _scanner.Targets.Single());
        Assert.AreEqual(AppScreen.Results, vm.Screen);
        Assert.Contains("ignored --register-shell", _log.Entries);
        Assert.HasCount(1, vm.Start.Volumes);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-INT-01")]
    public async Task Initialize_NoPath_StaysOnStart()
    {
        using var vm = Create();
        await vm.InitializeAsync(CommandLine.Parse([]));
        Assert.AreEqual(AppScreen.Start, vm.Screen);
        Assert.IsEmpty(_scanner.Targets);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-11")]
    public async Task Rescan_ScansLastPathAgain_ReplacingTree()
    {
        using var vm = Create();
        await vm.RescanAsync(); // nothing to rescan
        Assert.IsEmpty(_scanner.Targets);

        await vm.ScanPathAsync(@"D:\Work");
        var first = vm.Results!.Tree;
        await vm.RescanAsync();

        Assert.HasCount(2, _scanner.Targets);
        Assert.AreNotSame(first, vm.Results!.Tree);
        Assert.AreEqual(2, _compactor.Calls);
        Assert.Contains("previous-released False", _log.Entries, "the test still holds the first tree");
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    public async Task Browse_PickerResult_Scans_CancelDoesNothing()
    {
        using var vm = Create();
        await vm.BrowseFolderAsync();
        Assert.IsEmpty(_scanner.Targets);

        _picker.Result = @"E:\Photos";
        await vm.BrowseFolderAsync();
        Assert.AreEqual(@"E:\Photos", _scanner.Targets.Single());
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-PERF-02")]
    public async Task GoHome_KeepsTheResult_ANewScanReleasesIt()
    {
        using var vm = Create();
        vm.GoHome(); // already on start: nothing
        vm.ShowAnalysis(); // no result yet
        Assert.AreEqual(AppScreen.Start, vm.Screen);
        Assert.IsFalse(vm.HasResults);

        await vm.ScanPathAsync(@"D:\Work");
        var first = vm.Results!;
        vm.GoHome();

        Assert.AreEqual(AppScreen.Start, vm.Screen);
        Assert.AreSame(first, vm.Results);
        Assert.IsTrue(vm.HasResults);
        Assert.AreEqual(1, _compactor.Calls);

        vm.ShowAnalysis();
        Assert.AreEqual(AppScreen.Results, vm.Screen);
        Assert.AreSame(first, vm.Results);

        vm.GoHome();
        await vm.ScanPathAsync(@"D:\Other");

        Assert.AreNotSame(first, vm.Results);
        Assert.IsEmpty(first.Actions.Selection); // detached
        Assert.IsEmpty(first.FolderTree.Rows);
        Assert.AreEqual(2, _compactor.Calls);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    public async Task StartSubmitPath_UsesTextBox_AndClearsPreviousError()
    {
        using var vm = Create();
        vm.Start.PathText = "bad";
        await vm.Start.SubmitPathAsync();
        Assert.IsTrue(vm.Start.HasError);

        vm.Start.HasError = false; // closing the InfoBar
        Assert.AreEqual(string.Empty, vm.Start.ErrorMessage);

        vm.Start.PathText = "bad";
        await vm.Start.SubmitPathAsync();
        vm.Start.PathText = @"%SystemDrive%\Data";
        await vm.Start.SubmitPathAsync();
        Assert.IsFalse(vm.Start.HasError);
        Assert.HasCount(1, _scanner.Targets);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-03")]
    public void CancelWithoutScan_DoesNothing()
    {
        using var vm = Create();
        vm.CancelScan();
        Assert.IsFalse(vm.Progress.IsCancelling);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-03")]
    public async Task Finishing_StageShownWhileCompacting()
    {
        bool? finishingDuringCompact = null;
        MainViewModel? vm = null;
        var compactor = new CallbackCompactor(() => finishingDuringCompact = vm!.Progress.IsFinishing && vm.IsScanning);
        vm = new MainViewModel(new ScanServices(_scanner, _volumes, compactor, _log), new InlineDispatcher(), new FakeStrings(), _picker, new FakeActions().Services);
        await vm.ScanPathAsync(@"D:\Work");
        Assert.IsTrue(finishingDuringCompact);
        Assert.IsFalse(vm.Progress.CanCancel);
        vm.Dispose();
    }

    private sealed class CallbackCompactor(Action action) : Services.IMemoryCompactor
    {
        public void Compact() => action();
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public async Task Results_FocusIsNodeId_RootInitially()
    {
        using var vm = Create();
        await vm.ScanPathAsync(@"D:\Work");
        Assert.AreEqual(vm.Results!.Tree.Root, vm.Results.Focus);
        Assert.IsInstanceOfType<NodeId>(vm.Results.Focus);
    }
}
