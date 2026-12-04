using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Windows.Volumes;

namespace FreeSpaceManager.Windows.Tests.Volumes;

/// <summary>ARC-07. Read-only access to volume information.</summary>
[TestClass]
public sealed class VolumeServiceTests
{
    private static readonly string SystemRoot = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows))!;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public void GetVolumeRoots_ContainsSystemDrive()
    {
        var roots = new VolumeService().GetVolumeRoots();
        CollectionAssert.Contains(roots.ToList(), SystemRoot.ToUpperInvariant());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public void GetVolumeRoot_OfWindowsFolder_IsSystemDrive()
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Assert.AreEqual(SystemRoot, new VolumeService().GetVolumeRoot(Path.Combine(windows, "System32")), ignoreCase: true);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public async Task GetVolumeInfo_SystemDrive_IsReadyNtfs()
    {
        var info = await new VolumeService().GetVolumeInfoAsync(SystemRoot.TrimEnd('\\'), TestContext.CancellationToken);
        TestContext.WriteLine(info.ToString());
        Assert.AreEqual(VolumeStatus.Ready, info.Status);
        Assert.AreEqual(SystemRoot, info.RootPath, ignoreCase: true);
        Assert.AreEqual(DriveKind.Fixed, info.DriveKind);
        Assert.AreEqual("NTFS", info.FileSystem);
        Assert.AreNotEqual(0u, info.SerialNumber);
        Assert.IsGreaterThan(0L, info.ClusterSize);
        Assert.IsGreaterThan(0L, info.FreeBytes);
        Assert.IsGreaterThan(info.FreeBytes, info.TotalBytes);
        Assert.IsLessThanOrEqualTo(info.FreeBytes, info.AvailableBytes);
        Assert.AreEqual(info.TotalBytes - info.FreeBytes, info.UsedBytes);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public async Task GetVolumeInfo_MissingDrive_NotReady()
    {
        var service = new VolumeService();
        var used = service.GetVolumeRoots().Select(r => r[0]).ToHashSet();
        char letter = Enumerable.Range('D', 'Z' - 'D' + 1).Select(c => (char)c).FirstOrDefault(c => !used.Contains(c));
        if (letter == default)
        {
            Assert.Inconclusive("All drive letters are in use.");
        }

        var info = await service.GetVolumeInfoAsync($"{letter}:\\", TestContext.CancellationToken);
        Assert.AreEqual(VolumeStatus.NotReady, info.Status);
        Assert.AreNotEqual(0, info.Win32Error);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public async Task GetVolumeInfo_Timeout_ReturnsTimeoutStatus()
    {
        var info = await new VolumeService(TimeSpan.Zero).GetVolumeInfoAsync(SystemRoot, TestContext.CancellationToken);
        Assert.AreEqual(VolumeStatus.Timeout, info.Status);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task Probe_SystemDrive_Ready()
    {
        var probe = await new VolumeService().ProbeAsync(SystemRoot.TrimEnd('\\'), TestContext.CancellationToken);
        Assert.AreEqual(VolumeProbe.Ready, probe);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task Probe_MissingDrive_NotReadyWithCode()
    {
        var service = new VolumeService();
        var used = service.GetVolumeRoots().Select(r => r[0]).ToHashSet();
        char letter = Enumerable.Range('D', 'Z' - 'D' + 1).Select(c => (char)c).FirstOrDefault(c => !used.Contains(c));
        if (letter == default)
        {
            Assert.Inconclusive("All drive letters are in use.");
        }

        var probe = await service.ProbeAsync($"{letter}:\\", TestContext.CancellationToken);
        Assert.AreEqual(VolumeStatus.NotReady, probe.Status);
        Assert.AreNotEqual(0, probe.Win32Error);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    public async Task Probe_Timeout_ReturnsTimeoutStatus()
    {
        var probe = await new VolumeService(TimeSpan.Zero).ProbeAsync(SystemRoot, TestContext.CancellationToken);
        Assert.AreEqual(VolumeStatus.Timeout, probe.Status);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-01")]
    public void GetDriveKind_SystemDriveFixed_MissingUnknownOrNoRoot()
    {
        var service = new VolumeService();
        Assert.AreEqual(DriveKind.Fixed, service.GetDriveKind(SystemRoot));
        Assert.AreEqual(DriveKind.Fixed, service.GetDriveKind(SystemRoot.TrimEnd('\\')));
        var roots = service.GetVolumeRoots();
        char? missing = Enumerable.Range('A', 26).Select(c => (char)c).Cast<char?>().FirstOrDefault(c => !roots.Contains($"{c}:\\"));
        if (missing is { } letter)
        {
            CollectionAssert.DoesNotContain(new[] { DriveKind.Fixed, DriveKind.Removable, DriveKind.Network }, service.GetDriveKind($"{letter}:\\"));
        }
    }
}
