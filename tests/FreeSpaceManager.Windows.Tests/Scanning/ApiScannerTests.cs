using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Windows.Scanning;

namespace FreeSpaceManager.Windows.Tests.Scanning;

/// <summary>ApiScanner integration tests in temporary trees (only %TEMP%\FsmTest-&lt;GUID&gt;).</summary>
[TestClass]
public sealed class ApiScannerTests
{
    private static readonly ScanOptions Multi = new() { Parallelism = 8 };
    private static readonly ScanOptions Single = new() { Parallelism = 1 };

    public TestContext TestContext { get; set; } = null!;

    internal static Task<ScanResult> ScanAsync(string path, ScanOptions options, CancellationToken cancellationToken = default) =>
        new ApiScanner().ScanAsync(new ScanTarget(path), options, progress: null, cancellationToken);

    internal static NodeId Find(FileTree tree, string relative)
    {
        var current = tree.Root;
        foreach (string part in relative.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            var next = NodeId.None;
            foreach (var child in tree.GetChildren(current))
            {
                if (tree.GetName(child).Equals(part, StringComparison.Ordinal))
                {
                    next = child;
                    break;
                }
            }

            if (next.IsNone)
            {
                Assert.Fail($"Node '{relative}' not found (missing '{part}').");
            }

            current = next;
        }

        return current;
    }

    private static TempTree BuildNested(int dirs = 6, int filesPerDir = 5)
    {
        var tree = new TempTree();
        var random = new Random(12345);
        for (int d = 0; d < dirs; d++)
        {
            string dir = Path.Combine($"d{d}", $"sub{d % 3}", $"deep{d % 2}");
            tree.Dir(dir);
            for (int f = 0; f < filesPerDir; f++)
            {
                tree.File(Path.Combine(dir, $"f{f}.bin"), random.Next(0, 20_000));
            }

            tree.File($"d{d}\\top.txt", random.Next(0, 3000));
        }

        tree.Dir(@"empty\nested-empty");
        tree.File("zero.dat", 0);
        return tree;
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-04")]
    public async Task Scan_NestedTree_MatchesEnumerateFiles_AndSingleThread()
    {
        using var temp = BuildNested();
        var expected = Directory.EnumerateFiles(temp.Root, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 })
            .Select(f => new FileInfo(f).Length)
            .ToList();
        int expectedDirs = Directory.EnumerateDirectories(temp.Root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).Count();

        var multi = await ScanAsync(temp.Root, Multi, TestContext.CancellationToken);
        var single = await ScanAsync(temp.Root, Single, TestContext.CancellationToken);

        foreach (var result in new[] { multi, single })
        {
            var root = result.Tree.GetInfo(result.Tree.Root);
            Assert.IsFalse(result.Cancelled);
            Assert.IsTrue(result.RootAccessible);
            Assert.AreEqual(0, result.ErrorCount);
            Assert.AreEqual(expected.Count, root.FileCount);
            Assert.AreEqual(expectedDirs, root.DirCount);
            Assert.AreEqual(expected.Sum(), root.Logical);
            Assert.IsFalse(root.Flags.HasFlag(NodeTraits.Incomplete));
            Assert.AreEqual(expected.Count, result.Statistics.Files);
            Assert.AreEqual(expectedDirs, result.Statistics.Directories);
        }

        Assert.AreEqual(8, multi.Statistics.Parallelism);
        Assert.AreEqual(1, single.Statistics.Parallelism);
        Assert.AreEqual(multi.Tree.GetInfo(multi.Tree.Root).Allocated, single.Tree.GetInfo(single.Tree.Root).Allocated);
        Assert.AreEqual(multi.Statistics.Files, single.Statistics.Files);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-04")]
    public async Task Scan_FileEntries_HaveSizesIdsAndTimes()
    {
        using var temp = new TempTree();
        string file = temp.File("one.bin", 5000);

        var result = await ScanAsync(temp.Root, Single, TestContext.CancellationToken);

        var info = result.Tree.GetInfo(Find(result.Tree, "one.bin"));
        Assert.AreEqual(5000, info.Logical);
        Assert.IsGreaterThanOrEqualTo(5000, info.Allocated);
        Assert.AreNotEqual(UInt128.Zero, info.FileId);
        Assert.AreEqual(new FileInfo(file).LastWriteTimeUtc.ToFileTimeUtc(), info.LastWrite);
        Assert.AreEqual("bin", result.Tree.GetExtension(info.Id));
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-01")]
    public async Task Scan_UnicodeAndTrailingDotSpaceNames()
    {
        using var temp = new TempTree();
        temp.File("Папка 🚀\\файл ü.txt", 10);
        // Names with a trailing dot/space: only via \\?\.
        Directory.CreateDirectory(@"\\?\" + Path.Combine(temp.Root, "dot."));
        File.WriteAllBytes(@"\\?\" + Path.Combine(temp.Root, "dot.", "space "), new byte[7]);

        var result = await ScanAsync(temp.Root, Multi, TestContext.CancellationToken);

        Assert.AreEqual(10, result.Tree.GetInfo(Find(result.Tree, "Папка 🚀\\файл ü.txt")).Logical);
        Assert.AreEqual(7, result.Tree.GetInfo(Find(result.Tree, "dot.\\space ")).Logical);
        Assert.AreEqual(Path.Combine(temp.Root, "dot.", "space "), result.Tree.GetFullPath(Find(result.Tree, "dot.\\space ")));
        Assert.AreEqual(0, result.ErrorCount);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    public async Task Scan_PathsLongerThan260()
    {
        using var temp = new TempTree();
        string relative = string.Join('\\', Enumerable.Range(0, 6).Select(i => $"{i}" + new string('L', 60)));
        string file = temp.File(Path.Combine(relative, "deep.bin"), 123);
        Assert.IsGreaterThan(260, file.Length);

        var result = await ScanAsync(temp.Root, Multi, TestContext.CancellationToken);

        var node = Find(result.Tree, Path.Combine(relative, "deep.bin"));
        Assert.AreEqual(123, result.Tree.GetInfo(node).Logical);
        Assert.AreEqual(file, result.Tree.GetFullPath(node));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-06")]
    public async Task Scan_JunctionCycle_NotFollowed()
    {
        using var temp = new TempTree();
        temp.File(@"a\b\data.bin", 4000);
        temp.Junction(@"a\b\loop", temp.Root);
        temp.Junction(@"a\alias", Path.Combine(temp.Root, "a"));

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var result = await ScanAsync(temp.Root, Multi, timeout.Token);

        Assert.IsFalse(result.Cancelled);
        var loop = result.Tree.GetInfo(Find(result.Tree, @"a\b\loop"));
        Assert.IsTrue(loop.Flags.HasFlag(NodeTraits.LinkNotFollowed));
        Assert.AreEqual(ReparseTags.MountPoint, loop.ReparseTag);
        Assert.AreEqual(0, loop.Allocated);
        Assert.AreEqual(0, result.Tree.GetChildCount(loop.Id));
        Assert.AreEqual(4000, result.Tree.GetInfo(result.Tree.Root).Logical); // no double counting
        Assert.AreEqual(2, result.Statistics.ReparseLinksNotFollowed);
        Assert.AreEqual(4, result.Statistics.Directories); // a, b and both links: shown as folders, not entered
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-06")]
    public async Task Scan_RootIsJunction_FollowsToTarget()
    {
        using var temp = new TempTree();
        temp.File(@"real\x.bin", 300);
        string junction = temp.Junction("link", Path.Combine(temp.Root, "real"));

        var result = await ScanAsync(junction, Multi, TestContext.CancellationToken);

        Assert.AreEqual(300, result.Tree.GetInfo(result.Tree.Root).Logical);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-06")]
    public async Task Scan_Symlinks_AreLeavesNotFollowed()
    {
        using var temp = new TempTree();
        string target = temp.File(@"t\target.bin", 5000);
        try
        {
            File.CreateSymbolicLink(Path.Combine(temp.Root, "file-link"), target);
            Directory.CreateSymbolicLink(Path.Combine(temp.Root, "dir-link"), Path.Combine(temp.Root, "t"));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            Assert.Inconclusive($"Symlink creation requires Developer Mode or the privilege: {ex.Message}");
        }

        var result = await ScanAsync(temp.Root, Multi, TestContext.CancellationToken);

        var fileLink = result.Tree.GetInfo(Find(result.Tree, "file-link"));
        Assert.IsFalse(fileLink.IsDirectory);
        Assert.AreEqual(ReparseTags.Symlink, fileLink.ReparseTag);
        Assert.AreEqual(0, fileLink.Logical);
        var dirLink = result.Tree.GetInfo(Find(result.Tree, "dir-link"));
        Assert.IsTrue(dirLink.Flags.HasFlag(NodeTraits.LinkNotFollowed));
        Assert.AreEqual(5000, result.Tree.GetInfo(result.Tree.Root).Logical);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-09")]
    [DataRow(HardLinkMethod.ByHandle)]
    [DataRow(HardLinkMethod.ByName)]
    [DataRow(HardLinkMethod.Auto)]
    public async Task Scan_HardLinks_CountedOnce_OwnerIsMinimalPath(HardLinkMethod method)
    {
        if (method == HardLinkMethod.ByName && !FileStatProbe.ByNameAvailable)
        {
            Assert.Inconclusive("GetFileInformationByName is not available on this OS.");
        }

        using var temp = new TempTree();
        string original = temp.File(@"z\original.bin", 50_000);
        temp.HardLink(@"a\link.bin", original);
        temp.HardLink(@"m\link2.bin", original);
        temp.File(@"plain.bin", 1000);

        var counted = await ScanAsync(temp.Root, new ScanOptions { Parallelism = 4, CountHardLinks = true, HardLinkMethod = method }, TestContext.CancellationToken);
        var uncounted = await ScanAsync(temp.Root, new ScanOptions { Parallelism = 4 }, TestContext.CancellationToken);

        var tree = counted.Tree;
        var owner = tree.GetHardLinkOwner(Find(tree, @"z\original.bin"));
        Assert.AreEqual(Path.Combine(temp.Root, "a", "link.bin"), tree.GetFullPath(owner));
        Assert.IsTrue(tree.GetInfo(Find(tree, @"z\original.bin")).Flags.HasFlag(NodeTraits.HardLinkDup));
        Assert.IsTrue(tree.GetInfo(Find(tree, @"m\link2.bin")).Flags.HasFlag(NodeTraits.HardLinkDup));
        Assert.AreEqual(51_000, tree.GetInfo(tree.Root).Logical);
        Assert.AreEqual(3, counted.Statistics.HardLinkedFiles);
        Assert.AreEqual(4, counted.Statistics.HardLinkProbes);
        Assert.AreEqual(FileStatProbe.Resolve(method), counted.Statistics.HardLinkMethodUsed);

        Assert.AreEqual(151_000, uncounted.Tree.GetInfo(uncounted.Tree.Root).Logical);
        Assert.AreEqual(0, uncounted.Statistics.HardLinkProbes);
        Assert.IsNull(uncounted.Statistics.HardLinkMethodUsed);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-09")]
    public async Task Scan_HardLinks_RepeatedScansAreIdentical()
    {
        using var temp = new TempTree();
        string original = temp.File(@"b\x.bin", 9000);
        for (int i = 0; i < 5; i++)
        {
            temp.HardLink($@"d{i}\x.bin", original);
        }

        var options = new ScanOptions { Parallelism = 8, CountHardLinks = true };
        var first = await ScanAsync(temp.Root, options, TestContext.CancellationToken);
        var second = await ScanAsync(temp.Root, options, TestContext.CancellationToken);

        foreach (var dir in new[] { "b", "d0", "d1", "d2", "d3", "d4" })
        {
            Assert.AreEqual(first.Tree.GetInfo(Find(first.Tree, dir)).Allocated, second.Tree.GetInfo(Find(second.Tree, dir)).Allocated, dir);
        }

        Assert.AreEqual(9000, first.Tree.GetInfo(Find(first.Tree, "b")).Logical);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-04")]
    [DataRow(false, HardLinkMethod.Auto)]
    [DataRow(true, HardLinkMethod.ByName)]
    [DataRow(true, HardLinkMethod.ByHandle)]
    public async Task Scan_CompressedFiles_AllocatedOnDisk(bool countLinks, HardLinkMethod method)
    {
        if (method == HardLinkMethod.ByName && !FileStatProbe.ByNameAvailable)
        {
            Assert.Inconclusive("GetFileInformationByName is not available on this OS build.");
        }

        using var temp = new TempTree();
        string ntfs = temp.TextFile(@"c\ntfs.txt", 1 << 20);
        string lzx = temp.TextFile(@"c\lzx.txt", 1 << 20);
        temp.File(@"c\plain.bin", 100_000);
        TempTree.Run("compact.exe", $"/c \"{ntfs}\"");
        TempTree.Run("compact.exe", $"/c /exe:lzx \"{lzx}\"");

        var result = await ScanAsync(temp.Root, new ScanOptions { Parallelism = 4, CountHardLinks = countLinks, HardLinkMethod = method }, TestContext.CancellationToken);

        // NTFS compression: the on-disk size from the directory entry is correct, no refinement needed.
        var n = result.Tree.GetInfo(Find(result.Tree, @"c\ntfs.txt"));
        Assert.AreEqual(new FileInfo(ntfs).Length, n.Logical);
        Assert.AreNotEqual(0u, n.Attributes & FileAttributeBits.Compressed);
        Assert.IsGreaterThan(0, n.Allocated);
        Assert.IsLessThan(n.Logical / 2, n.Allocated, "NTFS-compressed allocation");

        // WOF/LZX: wof.sys hides the reparse point (neither attribute nor tag), the directory entry gives AllocationSize = 0
        // (verified 2026-11-21). The size is refined by a separate query (owner's decision, option B).
        var l = result.Tree.GetInfo(Find(result.Tree, @"c\lzx.txt"));
        Assert.AreEqual(new FileInfo(lzx).Length, l.Logical);
        Assert.IsFalse(l.IsDirectory);
        Assert.IsGreaterThan(0, l.Allocated, "WOF/LZX allocation must be refined");
        Assert.IsLessThan(l.Logical / 2, l.Allocated, $"WOF/LZX allocation {l.Allocated}");
        Assert.AreEqual(1, result.Statistics.AllocationRefined);
        Assert.AreEqual(countLinks ? 0 : 1, result.Statistics.AllocationProbes, "only the suspicious file is probed");
        TestContext.WriteLine($"LZX: logical {l.Logical}, allocated {l.Allocated}, attributes 0x{l.Attributes:X}, tag 0x{l.ReparseTag:X8}");

        // A regular file is not refined.
        Assert.IsGreaterThanOrEqualTo(100_000L, result.Tree.GetInfo(Find(result.Tree, @"c\plain.bin")).Allocated);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-02")]
    public async Task Scan_EmptyFolders_ArePresent()
    {
        using var temp = new TempTree();
        temp.Dir(@"e1\e2\e3");
        temp.Dir("e4");

        var result = await ScanAsync(temp.Root, Multi, TestContext.CancellationToken);

        var root = result.Tree.GetInfo(result.Tree.Root);
        Assert.AreEqual(4, root.DirCount);
        Assert.AreEqual(0, root.FileCount);
        Assert.AreEqual(0, root.Allocated);
        Assert.AreEqual(1, result.Tree.GetChildCount(Find(result.Tree, @"e1\e2")));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-05")]
    public async Task Scan_AccessDenied_MarksIncomplete_AndContinues()
    {
        using var temp = new TempTree();
        temp.File(@"ok\a.bin", 100);
        temp.File(@"locked\secret.bin", 100);
        temp.DenyList(Path.Combine(temp.Root, "locked"));

        var result = await ScanAsync(temp.Root, Multi, TestContext.CancellationToken);

        Assert.IsFalse(result.Cancelled);
        Assert.AreEqual(1, result.ErrorCount);
        Assert.AreEqual(Path.Combine(temp.Root, "locked"), result.Errors[0].Path);
        Assert.AreEqual(5, result.Errors[0].Win32Error);
        Assert.IsTrue(result.Tree.GetInfo(Find(result.Tree, "locked")).Flags.HasFlag(NodeTraits.Incomplete));
        Assert.AreEqual(100, result.Tree.GetInfo(Find(result.Tree, "ok")).Logical);
        Assert.IsFalse(result.Tree.GetInfo(result.Tree.Root).Flags.HasFlag(NodeTraits.Incomplete));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    public async Task Scan_MissingRoot_ReportsErrorWithoutException()
    {
        string missing = Path.Combine(Path.GetTempPath(), "FsmTest-" + Guid.NewGuid().ToString("D"));

        var result = await ScanAsync(missing, Multi, TestContext.CancellationToken);

        Assert.IsFalse(result.RootAccessible);
        Assert.AreEqual(1, result.ErrorCount);
        Assert.AreEqual(2, result.Errors[0].Win32Error);
        Assert.IsTrue(result.Tree.GetInfo(result.Tree.Root).Flags.HasFlag(NodeTraits.Incomplete));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    public async Task Scan_RootIsFile_ReportsError()
    {
        using var temp = new TempTree();
        string file = temp.File("f.bin", 1);

        var result = await ScanAsync(file, Single, TestContext.CancellationToken);

        Assert.IsFalse(result.RootAccessible);
        Assert.AreEqual(1, result.ErrorCount);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-03")]
    public async Task Scan_PreCancelled_ReturnsPartialResult()
    {
        using var temp = BuildNested();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var result = await ScanAsync(temp.Root, Multi, cts.Token);

        Assert.IsTrue(result.Cancelled);
        Assert.IsTrue(result.Tree.GetInfo(result.Tree.Root).Flags.HasFlag(NodeTraits.Incomplete));
        Assert.AreEqual(0, result.ErrorCount);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-03")]
    public async Task Scan_CancelledDuringScan_TreeIsConsistent()
    {
        using var temp = BuildNested(dirs: 300, filesPerDir: 3);
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress(_ => cts.Cancel());

        var result = await new ApiScanner().ScanAsync(
            new ScanTarget(temp.Root),
            new ScanOptions { Parallelism = 2, ProgressInterval = TimeSpan.FromMilliseconds(1) },
            progress,
            cts.Token);

        // The result is consistent whatever the race outcome: root aggregates = sum of children.
        var tree = result.Tree;
        long sum = 0;
        foreach (var child in tree.GetChildren(tree.Root))
        {
            sum += tree.GetInfo(child).Logical;
        }

        Assert.AreEqual(sum, tree.GetInfo(tree.Root).Logical);
        if (result.Cancelled)
        {
            TestContext.WriteLine($"Cancelled after {result.Statistics.Files} files.");
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-03")]
    public async Task Scan_Progress_ThrottledAndFinalReportMatches()
    {
        using var temp = BuildNested(dirs: 200, filesPerDir: 5);
        var reports = new List<ScanProgress>();
        var progress = new SyncProgress(p =>
        {
            lock (reports)
            {
                reports.Add(p);
            }
        });

        var result = await new ApiScanner().ScanAsync(new ScanTarget(temp.Root), new ScanOptions { Parallelism = 1 }, progress, CancellationToken.None);

        var last = reports[^1];
        Assert.AreEqual(result.Statistics.Files, last.Files);
        Assert.AreEqual(result.Statistics.Directories, last.Directories);
        var root = result.Tree.GetInfo(result.Tree.Root);
        Assert.AreEqual(root.Logical, last.Logical);
        // Progress sums directory entries; the tree may refine an allocation afterwards (WOF probe), so only a bound.
        Assert.IsGreaterThan(0, last.Allocated);
        Assert.IsLessThanOrEqualTo(root.Allocated, last.Allocated);
        double maxReports = (result.Elapsed.TotalMilliseconds / 100.0) + 2;
        Assert.IsLessThanOrEqualTo(maxReports, reports.Count, $"{reports.Count} reports in {result.Elapsed}");
    }

    /// <summary>IProgress without a synchronization context (synchronous call).</summary>
    private sealed class SyncProgress(Action<ScanProgress> handler) : IProgress<ScanProgress>
    {
        public void Report(ScanProgress value) => handler(value);
    }
}
