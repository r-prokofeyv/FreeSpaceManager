using FreeSpaceManager.Core.Shell;
using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>"Volume unavailable" after the scan (NFR-REL-03, ARC-07, UX-05; owner decisions 2026-12-04).</summary>
[TestClass]
public sealed class VolumeUnavailableTests
{
    private const string Root = @"D:\";

    private static readonly VolumeProbe Gone = new(VolumeStatus.NotReady, 21);
    private static readonly VolumeProbe NoAnswer = new(VolumeStatus.Timeout, 0);

    private readonly FakeVolumeService _volumes = new();
    private readonly ManualTimeProvider _time = new();
    private readonly FakeActions _fake = new();

    private VolumeWatch Watch() => new(_volumes, Root, _time, new InlineDispatcher(), _fake.Log);

    private async Task<ResultsViewModel> CreateAsync(VolumeWatch? watch = null)
    {
        var r = new ResultsViewModel(Trees.Result(Trees.Sample()), new DisplayContext(new FakeStrings()), null, _fake.Services, watch ?? Watch());
        await r.ContentLoad;
        return r;
    }

    private static ResultsViewModel Select(ResultsViewModel r, params string[] names)
    {
        r.ActivatePane(ActivePane.Content);
        r.Content.SetSelectedRows(names.Select(n => r.Content.Items.Single(x => x.Name == n)));
        return r;
    }

    private static long RootSize(ResultsViewModel r) => r.Tree.GetInfo(r.Tree.Root).Allocated;

    // ---------- Watch ----------

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public void PollsEvery5s_OnlyWhileWindowActive()
    {
        using var watch = Watch();

        _time.Advance(TimeSpan.FromSeconds(30));
        Assert.IsEmpty(_volumes.ProbedRoots, "inactive window — no probes");

        watch.SetWindowActive(true);
        Assert.HasCount(1, _volumes.ProbedRoots, "activation probes at once");
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.HasCount(3, _volumes.ProbedRoots);
        CollectionAssert.AreEqual(new[] { Root, Root, Root }, _volumes.ProbedRoots);

        watch.SetWindowActive(false);
        _time.Advance(TimeSpan.FromSeconds(30));
        Assert.HasCount(3, _volumes.ProbedRoots);
        Assert.AreEqual(0, _time.ActiveTimers);
        Assert.IsFalse(watch.IsUnavailable);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public void Failure_UnavailableAtOnce_PollingStops_Logged()
    {
        using var watch = Watch();
        watch.SetWindowActive(true);

        _volumes.ProbeDefault = Gone;
        _time.Advance(TimeSpan.FromSeconds(5));

        Assert.IsTrue(watch.IsUnavailable);
        Assert.AreEqual(0, _time.ActiveTimers);
        int probes = _volumes.ProbedRoots.Count;
        _time.Advance(TimeSpan.FromSeconds(60));
        watch.SetWindowActive(true);
        Assert.HasCount(probes, _volumes.ProbedRoots);
        CollectionAssert.AreEqual(new[] { (VolumeStatus.NotReady, 21) }, _fake.Log.VolumeLost);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task OneTimeout_StillAvailable_TwoInARow_Unavailable()
    {
        using var watch = Watch();
        _volumes.Probes.Enqueue(_ => Task.FromResult(NoAnswer));

        Assert.IsTrue(await watch.EnsureAvailableAsync());
        Assert.IsFalse(watch.IsUnavailable);
        Assert.HasCount(2, _volumes.ProbedRoots, "a timeout is probed once more at once");

        _volumes.Probes.Enqueue(_ => Task.FromResult(NoAnswer));
        _volumes.Probes.Enqueue(_ => Task.FromResult(NoAnswer));
        Assert.IsFalse(await watch.EnsureAvailableAsync());
        Assert.IsTrue(watch.IsUnavailable);
        CollectionAssert.AreEqual(new[] { (VolumeStatus.Timeout, 0) }, _fake.Log.VolumeLost);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task VolumeBack_StaysUnavailable()
    {
        using var watch = Watch();
        _volumes.Probes.Enqueue(_ => Task.FromResult(Gone));
        Assert.IsFalse(await watch.EnsureAvailableAsync());

        _volumes.ProbeDefault = VolumeProbe.Ready;
        Assert.IsFalse(await watch.EnsureAvailableAsync());
        Assert.IsTrue(watch.IsUnavailable);
        Assert.HasCount(1, _volumes.ProbedRoots);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task ConcurrentChecks_OneProbe()
    {
        using var watch = Watch();
        var answer = new TaskCompletionSource<VolumeProbe>();
        _volumes.Probes.Enqueue(_ => answer.Task);

        var first = watch.EnsureAvailableAsync();
        var second = watch.EnsureAvailableAsync();
        Assert.AreSame(first, second);
        answer.SetResult(VolumeProbe.Ready);

        Assert.IsTrue(await first);
        Assert.HasCount(1, _volumes.ProbedRoots);
        Assert.IsTrue(await watch.EnsureAvailableAsync());
        Assert.HasCount(2, _volumes.ProbedRoots, "a finished check is not reused");
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task Disposed_TimerStopped_ProbeCancelled_NotMarked()
    {
        var watch = Watch();
        _volumes.Probes.Enqueue(ct => Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => Gone, TaskScheduler.Default));
        watch.SetWindowActive(true);
        var running = watch.EnsureAvailableAsync();

        watch.Dispose();

        Assert.IsFalse(await running);
        Assert.IsFalse(watch.IsUnavailable);
        Assert.AreEqual(0, _time.ActiveTimers);
        Assert.IsFalse(await watch.EnsureAvailableAsync());
        Assert.IsEmpty(_fake.Log.VolumeLost);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task NoRoot_AlwaysAvailable_NoProbe()
    {
        using var watch = new VolumeWatch(_volumes, null, _time, new InlineDispatcher(), _fake.Log);
        watch.SetWindowActive(true);

        Assert.IsTrue(await watch.EnsureAvailableAsync());
        Assert.IsEmpty(_volumes.ProbedRoots);
        Assert.AreEqual(0, _time.ActiveTimers);
    }

    // ---------- Actions ----------

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task Unavailable_AllFileActionsDisabled_RecycleBinStays()
    {
        _volumes.ProbeDefault = Gone;
        var r = Select(await CreateAsync(), "z.txt");
        Assert.IsTrue(r.Actions.OpenCommand.CanExecute(null));
        _fake.Shell.Outcome = ShellOutcome.Failure(5);
        await r.Actions.PropertiesCommand.ExecuteAsync(null); // probe → gone; Windows not called
        Assert.IsTrue(r.Volume.IsUnavailable);

        Assert.IsFalse(r.Actions.OpenCommand.CanExecute(null));
        Assert.IsFalse(r.Actions.ShowInExplorerCommand.CanExecute(null));
        Assert.IsFalse(r.Actions.CopyPathCommand.CanExecute(null));
        Assert.IsFalse(r.Actions.PropertiesCommand.CanExecute(null));
        Assert.IsFalse(r.Actions.DeleteCommand.CanExecute(null));
        Assert.IsTrue(r.Actions.OpenRecycleBinCommand.CanExecute(null));

        // Direct calls (keys, Enter/double-click in "Contents") reach nothing either.
        await r.Actions.OpenAsync();
        await r.Actions.OpenNodeAsync(Trees.Find(r.Tree, "z.txt"));
        await r.Actions.ShowInExplorerAsync();
        await r.Actions.CopyPathAsync();
        await r.Actions.PropertiesAsync();
        await r.Actions.DeleteAsync();
        Assert.IsEmpty(_fake.Shell.Opened);
        Assert.IsEmpty(_fake.Shell.Explorer);
        Assert.IsEmpty(_fake.Shell.Properties);
        Assert.IsEmpty(_fake.Shell.Deletes);
        Assert.IsNull(_fake.Clipboard.Text);
        Assert.IsFalse(r.Actions.IsActionErrorOpen);
        Assert.HasCount(1, _volumes.ProbedRoots);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task VolumeAvailable_ActionsWorkAfterProbe()
    {
        var r = Select(await CreateAsync(), "z.txt");

        await r.Actions.OpenCommand.ExecuteAsync(null);
        await r.Actions.CopyPathCommand.ExecuteAsync(null);

        CollectionAssert.AreEqual(new[] { @"D:\Work\z.txt" }, _fake.Shell.Opened);
        Assert.AreEqual(@"D:\Work\z.txt", _fake.Clipboard.Text);
        Assert.HasCount(2, _volumes.ProbedRoots);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    [DataRow(21)]
    [DataRow(55)]
    [DataRow(3)]
    [DataRow(unchecked((int)0x80070015))]
    public async Task VolumeGoneError_VolumeBarInsteadOfActionError(int code)
    {
        var r = Select(await CreateAsync(), "z.txt");
        _fake.Shell.Outcome = ShellOutcome.Failure(code);
        _volumes.Probes.Enqueue(_ => Task.FromResult(VolumeProbe.Ready)); // pre-check before the action
        _volumes.Probes.Enqueue(_ => Task.FromResult(Gone));              // after the error

        await r.Actions.OpenCommand.ExecuteAsync(null);

        Assert.IsTrue(r.Volume.IsUnavailable);
        Assert.IsFalse(r.Actions.IsActionErrorOpen);
        Assert.HasCount(1, _fake.Shell.Opened);
        Assert.HasCount(1, _fake.Log.Entries);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task OtherError_VolumeAlive_ActionErrorAsBefore()
    {
        var r = Select(await CreateAsync(), "z.txt");
        _fake.Shell.Outcome = ShellOutcome.Failure(3); // a "volume gone" code, but the volume answers: the file is gone

        await r.Actions.OpenCommand.ExecuteAsync(null);
        Assert.IsTrue(r.Actions.IsActionErrorOpen);
        Assert.IsFalse(r.Volume.IsUnavailable);

        _fake.Shell.Outcome = ShellOutcome.Failure(5); // access denied: no extra probe
        int probes = _volumes.ProbedRoots.Count;
        await r.Actions.PropertiesCommand.ExecuteAsync(null);
        Assert.IsTrue(r.Actions.IsActionErrorOpen);
        Assert.HasCount(probes + 1, _volumes.ProbedRoots);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task RecycleBinError_ShownWithoutVolumeProbe()
    {
        _volumes.ProbeDefault = Gone;
        var r = await CreateAsync();
        _fake.Shell.Outcome = ShellOutcome.Failure(3); // a "volume gone" code, but the Recycle Bin is not on the scanned volume

        await r.Actions.OpenRecycleBinCommand.ExecuteAsync(null);

        Assert.IsTrue(r.Actions.IsActionErrorOpen);
        Assert.IsEmpty(_volumes.ProbedRoots);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task VolumeLost_OpenActionErrorClosed()
    {
        var r = Select(await CreateAsync(), "z.txt");
        _fake.Shell.Outcome = ShellOutcome.Failure(5);
        await r.Actions.OpenCommand.ExecuteAsync(null);
        Assert.IsTrue(r.Actions.IsActionErrorOpen);

        _volumes.ProbeDefault = Gone;
        r.Volume.SetWindowActive(true);

        Assert.IsTrue(r.Volume.IsUnavailable);
        Assert.IsFalse(r.Actions.IsActionErrorOpen);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    [DataRow(3, true)]
    [DataRow(21, true)]
    [DataRow(53, true)]
    [DataRow(55, true)]
    [DataRow(67, true)]
    [DataRow(1231, true)]
    [DataRow(unchecked((int)0x80070037), true)]
    [DataRow(2, false)]
    [DataRow(5, false)]
    [DataRow(1223, false)]
    [DataRow(unchecked((int)0x80004005), false)]
    public void VolumeGoneCodes(int code, bool expected) =>
        Assert.AreEqual(expected, SelectionActionsViewModel.IsVolumeGoneError(code));

    // ---------- Deletion ----------

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task Delete_VolumeGoneBefore_NothingCalled_ModelUnchanged()
    {
        _volumes.ProbeDefault = Gone;
        var r = Select(await CreateAsync(), "z.txt", "small");

        await r.Actions.DeleteCommand.ExecuteAsync(null);

        Assert.IsEmpty(_fake.Shell.Deletes);
        Assert.AreEqual(1000, RootSize(r));
        Assert.IsTrue(r.Volume.IsUnavailable);
        Assert.IsFalse(r.Actions.IsDeleteMessageOpen);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task Delete_VolumeGoneDuring_OnlyReportedLeaveModel()
    {
        _fake.Shell.DeleteHandler = p => Task.FromResult(new DeleteResult(
            [new DeleteItemResult(p[0], DeleteOutcome.Recycled, []), new DeleteItemResult(p[1], DeleteOutcome.Missing, [])]));
        _volumes.Probes.Enqueue(_ => Task.FromResult(VolumeProbe.Ready)); // before
        _volumes.Probes.Enqueue(_ => Task.FromResult(Gone));              // after
        var r = Select(await CreateAsync(), "z.txt", "small");

        await r.Actions.DeleteCommand.ExecuteAsync(null);
        await r.ContentLoad;

        Assert.AreEqual(750, RootSize(r), "z.txt reported recycled; small stays");
        CollectionAssert.AreEqual(new[] { "big", "small", "empty" }, r.Content.Items.Select(i => i.Name).ToArray());
        Assert.AreEqual("Delete_RecycledFormat(250 B)", r.Actions.DeleteMessage);
        Assert.IsTrue(r.Volume.IsUnavailable);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-09")]
    public async Task Delete_VolumeAlive_MissingStillLeavesModel()
    {
        _fake.Shell.DeleteHandler = p => Task.FromResult(FakeShell.Uniform(p, DeleteOutcome.Missing));
        var r = Select(await CreateAsync(), "small");

        await r.Actions.DeleteCommand.ExecuteAsync(null);

        Assert.AreEqual(950, RootSize(r));
        Assert.IsFalse(r.Volume.IsUnavailable);
    }

    // ---------- Main window ----------

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task MainViewModel_WatchesScanVolume_WhileWindowActive_NewScanResets()
    {
        var scanner = new FakeScanner();
        using var vm = new MainViewModel(new ScanServices(scanner, _volumes, new FakeCompactor(), new FakeLog()), new InlineDispatcher(), new FakeStrings(), new FakePicker(), _fake.Services)
        {
            TimeProvider = _time,
        };
        vm.SetWindowActive(true);

        await vm.ScanPathAsync(@"D:\Work");
        CollectionAssert.AreEqual(new[] { @"D:\" }, _volumes.ProbedRoots, "probed at once: the window is active");

        _volumes.ProbeDefault = Gone;
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.IsTrue(vm.Results!.Volume.IsUnavailable);

        vm.SetWindowActive(false);
        _volumes.ProbeDefault = VolumeProbe.Ready;
        await vm.RescanAsync();
        Assert.IsFalse(vm.Results!.Volume.IsUnavailable, "a new scan starts unblocked");
        Assert.AreEqual(0, _time.ActiveTimers, "inactive window, old watch disposed");
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    [DataRow(@"D:\Work", false, @"D:\", @"D:\")]
    [DataRow(@"D:\mnt\usb\x", false, @"D:\mnt\usb\", @"D:\mnt\usb\")]  // mounted folder: its volume
    [DataRow(@"Q:\data", false, @"C:\", @"Q:\")]                       // subst Q: → C:\…: the letter itself
    [DataRow(@"Q:\data", false, null, @"Q:\")]
    [DataRow(@"\\server\share\dir", true, null, @"\\server\share\")]
    public void WatchRoot(string path, bool isUnc, string? volumeRoot, string expected) =>
        Assert.AreEqual(expected, MainViewModel.WatchRoot(path, isUnc, volumeRoot));

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task MainViewModel_UncScan_WatchesShareRoot()
    {
        using var vm = new MainViewModel(new ScanServices(new FakeScanner(), _volumes, new FakeCompactor(), new FakeLog()), new InlineDispatcher(), new FakeStrings(), new FakePicker(), _fake.Services)
        {
            TimeProvider = _time,
        };

        await vm.ScanPathAsync(@"\\server\share\dir");
        vm.SetWindowActive(true);

        CollectionAssert.AreEqual(new[] { @"\\server\share\" }, _volumes.ProbedRoots);
    }
}
