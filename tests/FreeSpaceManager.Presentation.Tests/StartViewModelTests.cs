using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

namespace FreeSpaceManager.Presentation.Tests;

[TestClass]
public sealed class StartViewModelTests
{
    private readonly FakeScanner _scanner = new();
    private readonly FakeVolumeService _volumes = new();

    private MainViewModel Create() =>
        new(new ScanServices(_scanner, _volumes, new FakeCompactor(), new FakeLog()), new InlineDispatcher(), new FakeStrings(), new FakePicker(), new FakeActions().Services);

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-01")]
    public async Task Volumes_LettersImmediately_InfoAsync_FilteredByKind()
    {
        var release = new TaskCompletionSource<VolumeInfo>();
        _volumes.Kinds[@"C:\"] = DriveKind.Fixed;
        _volumes.Kinds[@"D:\"] = DriveKind.CdRom;
        _volumes.Kinds[@"E:\"] = DriveKind.Removable;
        _volumes.Kinds[@"Z:\"] = DriveKind.Network;
        _volumes.Kinds[@"R:\"] = DriveKind.RamDisk;
        _volumes.Infos[@"C:\"] = _ => release.Task;
        using var vm = Create();

        var load = vm.Start.LoadVolumesAsync();

        // First frame: drive letters are already there, details are loading (FR-SCAN-01 AC1).
        Assert.AreSequenceEqual(["C:", "E:", "Z:"], vm.Start.Volumes.Select(v => v.Letter));
        var c = vm.Start.Volumes[0];
        Assert.IsTrue(c.IsLoading);
        Assert.AreEqual("Volume_Loading", c.StatusText);
        Assert.AreEqual(string.Empty, c.KindText);
        Assert.AreEqual("Volume_KindUsb", vm.Start.Volumes[1].KindText);
        Assert.AreEqual("Volume_KindNetwork", vm.Start.Volumes[2].KindText);
        Assert.IsTrue(vm.Start.Volumes[2].IsSlow);
        Assert.IsFalse(c.IsSlow);

        release.SetResult(FakeVolumeService.Ready(@"C:\", total: 4L << 30, free: 1L << 30));
        await load;

        Assert.AreEqual(VolumeCardState.Ready, c.State);
        Assert.IsTrue(c.HasData);
        Assert.AreEqual(@"Volume_TitleFormat(System|C:)", c.Title);
        Assert.AreEqual("Volume_KindSsd", c.KindText);
        Assert.AreEqual("NTFS", c.FileSystem);
        Assert.AreEqual(75, c.UsedPercent, 1e-9);
        Assert.AreEqual("Volume_FreeFormat(1.00 GB|4.00 GB)", c.FreeText);
        Assert.AreEqual(c.FreeText, c.StatusText);
        Assert.AreEqual(VolumeCardState.Unavailable, vm.Start.Volumes[1].State);
        Assert.AreEqual("Volume_Unavailable", vm.Start.Volumes[1].StatusText);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-01")]
    [DataRow(1000L, 99L, true)]
    [DataRow(1000L, 100L, false)]
    public async Task Volume_TypeLine_AndLowSpaceUnder10Percent(long total, long free, bool low)
    {
        _volumes.Kinds[@"C:\"] = DriveKind.Fixed;
        _volumes.Infos[@"C:\"] = _ => Task.FromResult(FakeVolumeService.Ready(@"C:\", total, free));
        using var vm = Create();
        await vm.Start.LoadVolumesAsync();

        var c = vm.Start.Volumes.Single();
        Assert.AreEqual("Volume_KindSsd \u00B7 NTFS", c.TypeText);
        Assert.AreEqual(low, c.HasLowSpace);
        Assert.AreEqual(!low, c.HasNormalSpace);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    public void Analyze_UnavailableWhileThePathIsEmpty()
    {
        using var vm = Create();
        Assert.IsFalse(vm.Start.SubmitPathCommand.CanExecute(null));

        vm.Start.PathText = "   ";
        Assert.IsFalse(vm.Start.SubmitPathCommand.CanExecute(null));

        vm.Start.PathText = @"D:\Work";
        Assert.IsTrue(vm.Start.SubmitPathCommand.CanExecute(null));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-01")]
    public async Task Volume_Timeout_ShowsNotResponding()
    {
        _volumes.Kinds[@"Z:\"] = DriveKind.Network;
        _volumes.Infos[@"Z:\"] = _ => Task.FromResult(VolumeInfo.Unavailable(@"Z:\", VolumeStatus.Timeout, 0));
        using var vm = Create();
        await vm.Start.LoadVolumesAsync();

        var z = vm.Start.Volumes.Single();
        Assert.AreEqual(VolumeCardState.NotResponding, z.State);
        Assert.AreEqual("Volume_NotResponding", z.StatusText);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-01")]
    public async Task Volume_NoLabel_TitleIsLetter_HddKind()
    {
        _volumes.Kinds[@"F:\"] = DriveKind.Fixed;
        _volumes.Infos[@"F:\"] = _ => Task.FromResult(FakeVolumeService.Ready(@"F:\", 100, 50, StorageKind.Hdd, label: ""));
        using var vm = Create();
        await vm.Start.LoadVolumesAsync();

        var f = vm.Start.Volumes.Single();
        Assert.AreEqual("F:", f.Title);
        Assert.AreEqual("Volume_KindHdd", f.KindText);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-01")]
    public async Task VolumeClick_ScansRoot()
    {
        _volumes.Kinds[@"C:\"] = DriveKind.Fixed;
        using var vm = Create();
        await vm.Start.LoadVolumesAsync();

        await vm.Start.Volumes[0].ScanAsync();
        Assert.AreEqual(@"C:\", _scanner.Targets.Single());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-01")]
    public async Task Reload_CancelsPendingInfo_AndReplacesCards()
    {
        _volumes.Kinds[@"C:\"] = DriveKind.Fixed;
        _volumes.Infos[@"C:\"] = ct => Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => VolumeInfo.Unavailable(@"C:\", VolumeStatus.NotReady, 0), TaskScheduler.Default);
        using var vm = Create();
        var first = vm.Start.LoadVolumesAsync();
        var firstCard = vm.Start.Volumes[0];

        _volumes.Infos[@"C:\"] = _ => Task.FromResult(FakeVolumeService.Ready(@"C:\", 100, 10));
        await vm.Start.LoadVolumesAsync();
        await first;

        Assert.HasCount(1, vm.Start.Volumes);
        Assert.AreNotSame(firstCard, vm.Start.Volumes[0]);
        Assert.IsTrue(firstCard.IsLoading, "stale result is not applied");
        Assert.IsTrue(vm.Start.Volumes[0].HasData);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-01")]
    public void KindFor_RemovableStorage_IsUsb()
    {
        var s = new FakeStrings();
        Assert.AreEqual("Volume_KindUsb", VolumeItemViewModel.KindFor(DriveKind.Fixed, StorageKind.Removable, s));
        Assert.AreEqual(string.Empty, VolumeItemViewModel.KindFor(DriveKind.Fixed, StorageKind.Network, s));
    }
}
