using System.Diagnostics;
using System.Globalization;

using FreeSpaceManager.Core;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Windows.Scanning;
using FreeSpaceManager.Windows.Volumes;

using ScanBench;

// ScanBench (I1): synthetic dataset S/L, scan, time, memory, mode comparison (05, I1; NFR-PERF).
// Real paths are only read; changes only in %TEMP%\FsmBench-<GUID>.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine($"ScanBench {AppInfo.Version}, {(Debugger.IsAttached ? "debugger" : "no debugger")}, {Environment.ProcessorCount} logical CPUs");
#if DEBUG
Console.WriteLine("WARNING: Debug build — measurements must be taken in Release.");
#endif

if (args.Length == 0)
{
    PrintUsage();
    return 0;
}

var options = Options.Parse(args.AsSpan(1));
try
{
    return args[0] switch
    {
        "scan" => await Commands.ScanAsync(options).ConfigureAwait(false),
        "links" => await Commands.LinksAsync(options).ConfigureAwait(false),
        "compare" => await Commands.CompareAsync(options).ConfigureAwait(false),
        "model" => Commands.Model(options),
        "generate" => Commands.Generate(options),
        "clean" => Commands.Clean(options),
        _ => Usage(),
    };
}
catch (ArgumentException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}

static int Usage()
{
    PrintUsage();
    return 2;
}

static void PrintUsage()
{
    Console.WriteLine("""
        Usage:
          scan <path> [--runs N] [--parallelism N] [--links off|auto|byname|byhandle] [--no-expand-cloud]
              Scan N times (first run warms the cache), print time, counts, sizes, aggregation time,
              Private Bytes after full GC with the last tree loaded (NFR-PERF-01/02/06).
          links <path> [--runs N] [--parallelism N] [--sub <relative path>]...
              Hard link overhead: off vs ByName vs ByHandle, interleaved, median (FR-SCAN-09 KP2/KP3, ADR-007).
          compare <path> [--parallelism N]
              Multi-thread vs single-thread vs Directory.EnumerateFiles (FR-SCAN-04 KP2).
          model S|L [--seed N]
              Build the dataset shape in memory (no disk): aggregation + sort time and model memory.
          generate S|L [--seed N] [--parallelism N] [--dry-run]
              Estimate (--dry-run) or write the dataset to %TEMP%\FsmBench-<GUID>.
          clean <%TEMP%\FsmBench-GUID>
              Delete a generated dataset (refuses any other path).
        """);
}

namespace ScanBench
{
    internal sealed class Options
    {
        public string? Target { get; private set; }

        public int Runs { get; private set; } = 3;

        public int? Parallelism { get; private set; }

        public string Links { get; private set; } = "off";

        public int Seed { get; private set; } = 20261121;

        public bool DryRun { get; private set; }

        public bool NoExpandCloud { get; private set; }

        public List<string> Subpaths { get; } = [];

        public static Options Parse(ReadOnlySpan<string> args)
        {
            var o = new Options();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                switch (a)
                {
                    case "--runs": o.Runs = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                    case "--parallelism": o.Parallelism = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                    case "--links": o.Links = args[++i].ToLowerInvariant(); break;
                    case "--seed": o.Seed = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                    case "--sub": o.Subpaths.Add(args[++i]); break;
                    case "--dry-run": o.DryRun = true; break;
                    case "--no-expand-cloud": o.NoExpandCloud = true; break;
                    default:
                        if (a.StartsWith("--", StringComparison.Ordinal) || o.Target is not null)
                        {
                            throw new ArgumentException($"Unexpected argument '{a}'.");
                        }

                        o.Target = a;
                        break;
                }
            }

            return o;
        }

        public string RequireTarget() => Target ?? throw new ArgumentException("Path or dataset kind is required.");

        public ScanOptions ScanOptions(string links) => new()
        {
            Parallelism = Parallelism,
            DoNotExpandNotLoadedCloudFolders = NoExpandCloud,
            CountHardLinks = links != "off",
            HardLinkMethod = links switch
            {
                "byname" => HardLinkMethod.ByName,
                "byhandle" => HardLinkMethod.ByHandle,
                "auto" or "off" => HardLinkMethod.Auto,
                _ => throw new ArgumentException($"Unknown --links value '{links}'."),
            },
        };
    }

    internal static class Commands
    {
        public static async Task<int> ScanAsync(Options o)
        {
            string path = o.RequireTarget();
            var scanOptions = o.ScanOptions(o.Links);
            long baseline = PrivateBytesAfterGc();
            Console.WriteLine($"Private Bytes before scan: {Mb(baseline)}");
            var times = new List<double>();
            var completes = new List<double>();
            ScanResult? last = null;
            for (int run = 1; run <= o.Runs; run++)
            {
                last = null;
                PrivateBytesAfterGc();
                var result = await ScanOnceAsync(path, scanOptions).ConfigureAwait(false);
                PrintRun($"run {run}", result);
                if (run > 1 || o.Runs == 1)
                {
                    times.Add(result.Elapsed.TotalSeconds);
                    completes.Add(result.Statistics.CompleteElapsed.TotalMilliseconds);
                }

                last = result;
            }

            Console.WriteLine($"Warm median: scan {Median(times):F2} s, aggregation+sort {Median(completes):F0} ms");
            long after = PrivateBytesAfterGc();
            var root = last!.Tree.GetInfo(last.Tree.Root);
            long nodes = root.FileCount + root.DirCount + 1;
            Console.WriteLine($"Private Bytes after full GC with tree loaded: {Mb(after)} (delta {Mb(after - baseline)}, {(after - baseline) / (double)nodes:F0} B/node, {nodes:N0} nodes, name chars {last.Tree.NameChars:N0})");
            PrintGcHeap();
            await PrintUnaccountedAsync(path, last).ConfigureAwait(false);
            GC.KeepAlive(last);
            return 0;
        }

        /// <summary>FR-SCAN-10 for a volume-root scan: volume used − sum of "On disk".</summary>
        private static async Task PrintUnaccountedAsync(string path, ScanResult result)
        {
            var volumes = new VolumeService();
            string? volumeRoot = volumes.GetVolumeRoot(path);
            if (volumeRoot is null || !UnaccountedSpace.IsVolumeRoot(path, volumeRoot))
            {
                return;
            }

            var volume = await volumes.GetVolumeInfoAsync(volumeRoot, CancellationToken.None).ConfigureAwait(false);
            if (volume.Status != VolumeStatus.Ready)
            {
                Console.WriteLine($"Volume {volumeRoot}: {volume.Status} ({volume.Win32Error})");
                return;
            }

            var u = UnaccountedSpace.Apply(result.Tree, volume);
            Console.WriteLine($"Volume {volumeRoot} {volume.FileSystem}: used {Gb(volume.UsedBytes)}, unaccounted {Gb(u.Difference)} ({u.Difference * 100.0 / volume.UsedBytes:F1}% of used){(u.NeedsWarning ? " — WARNING: scan sum exceeds used space" : string.Empty)}");
        }

        public static async Task<int> LinksAsync(Options o)
        {
            string path = o.RequireTarget();
            string[] modes = ["off", "byname", "byhandle"];
            if (!ApiScanner.HardLinkByNameAvailable)
            {
                Console.WriteLine("GetFileInformationByName is not available — ByName falls back to ByHandle.");
            }

            Console.WriteLine("Warm-up run (off):");
            PrintRun("warm-up", await ScanOnceAsync(path, o.ScanOptions("off")).ConfigureAwait(false));
            var times = modes.ToDictionary(m => m, _ => new List<double>());
            for (int run = 1; run <= o.Runs; run++)
            {
                foreach (string mode in modes)
                {
                    var result = await ScanOnceAsync(path, o.ScanOptions(mode)).ConfigureAwait(false);
                    PrintRun($"run {run} {mode,-8}", result);
                    foreach (string sub in o.Subpaths)
                    {
                        var node = Find(result.Tree, sub);
                        string size = node.IsNone ? "not found" : Gb(result.Tree.GetInfo(node).Allocated);
                        Console.WriteLine($"    {sub}: on disk {size}");
                    }

                    times[mode].Add(result.Elapsed.TotalSeconds);
                }
            }

            double off = Median(times["off"]);
            foreach (string mode in modes)
            {
                double m = Median(times[mode]);
                Console.WriteLine($"Median {mode,-8}: {m:F2} s, overhead {(m - off) / off * 100:F1}%");
            }

            return 0;
        }

        public static async Task<int> CompareAsync(Options o)
        {
            string path = o.RequireTarget();
            var multi = await ScanOnceAsync(path, new ScanOptions { Parallelism = o.Parallelism }).ConfigureAwait(false);
            PrintRun("multi ", multi);
            var single = await ScanOnceAsync(path, new ScanOptions { Parallelism = 1 }).ConfigureAwait(false);
            PrintRun("single", single);

            var stopwatch = Stopwatch.StartNew();
            var enumeration = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };
            long files = 0;
            long logical = 0;
            foreach (var info in new DirectoryInfo(path).EnumerateFiles("*", enumeration))
            {
                files++;
                logical += info.Length;
            }

            long dirs = new DirectoryInfo(path).EnumerateDirectories("*", enumeration).LongCount();
            stopwatch.Stop();
            Console.WriteLine($"EnumerateFiles: {stopwatch.Elapsed.TotalSeconds,7:F2} s  files {files:N0}  dirs {dirs:N0}  logical {logical:N0}");

            var m = multi.Tree.GetInfo(multi.Tree.Root);
            var s = single.Tree.GetInfo(single.Tree.Root);
            bool equal = m.FileCount == s.FileCount && m.DirCount == s.DirCount && m.Logical == s.Logical && m.Allocated == s.Allocated;
            bool matchesEnumeration = m.FileCount == files && m.DirCount == dirs && m.Logical == logical;
            Console.WriteLine($"multi == single: {equal}; multi == EnumerateFiles (files, dirs, logical): {matchesEnumeration}");
            return equal && matchesEnumeration ? 0 : 1;
        }

        public static int Model(Options o)
        {
            var spec = DatasetSpec.Create(o.RequireTarget(), o.Seed);
            long baseline = PrivateBytesAfterGc();
            var stopwatch = Stopwatch.StartNew();
            var tree = new FileTree(@"X:\FsmBench", NodeData.Directory());
            var ids = new NodeId[spec.Dirs.Length];
            ids[0] = tree.Root;
            for (int i = 1; i < spec.Dirs.Length; i++)
            {
                ids[i] = tree.AddChild(ids[spec.Dirs[i].Parent], spec.Dirs[i].Name, NodeData.Directory());
            }

            foreach (var f in spec.Files)
            {
                long allocated = f.Size > DatasetSpec.ResidentEstimate ? (f.Size + 4095L) / 4096 * 4096 : 0;
                tree.AddChild(ids[f.Directory], f.Name, NodeData.File(f.Size, allocated));
            }

            Console.WriteLine($"Build: {stopwatch.Elapsed.TotalMilliseconds:F0} ms ({spec.Files.Length:N0} files, {spec.Dirs.Length - 1:N0} dirs)");
            int fileCount = spec.Files.Length;
            int dirCount = spec.Dirs.Length;
            spec = null;
            ids = null;

            var completes = new List<double>();
            for (int run = 1; run <= o.Runs; run++)
            {
                stopwatch.Restart();
                tree.Complete(attributeHardLinks: true);
                stopwatch.Stop();
                completes.Add(stopwatch.Elapsed.TotalMilliseconds);
                Console.WriteLine($"Complete (aggregation + sort) run {run}: {stopwatch.Elapsed.TotalMilliseconds:F0} ms");
            }

            Console.WriteLine($"Median aggregation + sort: {Median(completes):F0} ms");
            TopFiles(tree, o.Runs);
            Sunburst(tree, o.Runs);
            long after = PrivateBytesAfterGc();
            long nodes = fileCount + dirCount;
            Console.WriteLine($"Private Bytes: {Mb(after)} (model delta {Mb(after - baseline)}, {(after - baseline) / (double)nodes:F0} B/node)");
            PrintGcHeap();
            GC.KeepAlive(tree);
            return 0;
        }

        /// <summary>
        /// Top-1000 files with names and relative paths (FR-LIST-02, NFR-PERF-06 ≤ 200 ms): from the root and from the
        /// first-level folder with the most files; "sorted" — the mode the children are sorted by, "other" — the other mode.
        /// </summary>
        private static void TopFiles(FileTree tree, int runs)
        {
            var (deep, most) = BiggestFirstLevelFolder(tree);
            var other = OtherMode(tree);
            foreach (var (label, focus, mode) in new[] { ("root, sorted", tree.Root, tree.SortMode), ("root, other", tree.Root, other), ($"folder ({most:N0} files), sorted", deep, tree.SortMode) })
            {
                var times = new List<double>();
                for (int run = 1; run <= runs; run++)
                {
                    var stopwatch = Stopwatch.StartNew();
                    var top = tree.GetLargestFiles(focus, 1000, mode);
                    long chars = 0;
                    foreach (var id in top)
                    {
                        chars += tree.GetName(id).Length + tree.GetRelativePath(tree.GetParent(id), focus).Length;
                    }

                    stopwatch.Stop();
                    times.Add(stopwatch.Elapsed.TotalMilliseconds);
                    GC.KeepAlive(chars);
                }

                Console.WriteLine($"Top-1000 {label}: median {Median(times):F1} ms, max {times.Max():F1} ms ({runs} runs)");
            }

            // "Types" from the root (FR-LIST-03) and the top-1000 of one category (click in "Types"), with the Windows hint as in the app.
            var classifier = new FreeSpaceManager.Core.Categories.FileCategoryClassifier(new FreeSpaceManager.Windows.Categories.PerceivedTypeHint());
            var typeTimes = new List<double>();
            var filteredTimes = new List<double>();
            for (int run = 1; run <= runs; run++)
            {
                var stopwatch = Stopwatch.StartNew();
                var map = classifier.MapExtensions(tree);
                var totals = new FreeSpaceManager.Core.Categories.CategoryTotals(tree.GetFileTotals(tree.Root, tree.SortMode), map);
                stopwatch.Stop();
                typeTimes.Add(stopwatch.Elapsed.TotalMilliseconds);
                GC.KeepAlive(totals);

                stopwatch.Restart();
                var top = tree.GetLargestFiles(tree.Root, 1000, tree.SortMode, (ext, attributes) =>
                    FreeSpaceManager.Core.Categories.FileCategoryClassifier.Classify(map, ext, attributes) == FreeSpaceManager.Core.Categories.FileCategory.Documents);
                stopwatch.Stop();
                filteredTimes.Add(stopwatch.Elapsed.TotalMilliseconds);
                GC.KeepAlive(top);
            }

            Console.WriteLine($"Types (root): median {Median(typeTimes):F1} ms, max {typeTimes.Max():F1} ms ({runs} runs)");
            Console.WriteLine($"Top-1000 Documents (root): median {Median(filteredTimes):F1} ms, max {filteredTimes.Max():F1} ms ({runs} runs)");
        }

        /// <summary>
        /// Sunburst layout of a new focus (FR-VIZ-01, NFR-PERF-06 ≤ 50 ms): the root in both size modes, the first-level folder
        /// with the most files, and a separate in-memory folder of 100,000 small files next to one large file (FR-VIZ-02 AC1).
        /// </summary>
        private static void Sunburst(FileTree tree, int runs)
        {
            var (deep, most) = BiggestFirstLevelFolder(tree);
            var flat = new FileTree(@"X:\Flat", NodeData.Directory());
            flat.AddChild(flat.Root, "big.iso", NodeData.File(400_000_000, 400_000_000));
            for (int i = 0; i < 100_000; i++)
            {
                flat.AddChild(flat.Root, $"f{i:D6}.txt", NodeData.File(1000, 4096));
            }

            flat.Complete(attributeHardLinks: false);
            var other = OtherMode(tree);
            foreach (var (label, source, focus, mode, colors) in new[]
            {
                ("root, sorted", tree, tree.Root, tree.SortMode, false),
                ("root, other", tree, tree.Root, other, false),
                ($"folder ({most:N0} files), sorted", tree, deep, tree.SortMode, false),
                ("100,000 small files", flat, flat.Root, flat.SortMode, false),
                ("root, sorted, type/age color keys", tree, tree.Root, tree.SortMode, true), // FR-VIZ-05
            })
            {
                var times = new List<double>();
                int segments = 0;
                for (int run = 1; run <= runs; run++)
                {
                    var stopwatch = Stopwatch.StartNew();
                    var coloring = colors
                        ? new FreeSpaceManager.Core.Charts.SunburstColoring(
                            FreeSpaceManager.Core.Categories.FileCategoryClassifier.Default.MapExtensions(source), DateTime.UtcNow.ToFileTimeUtc())
                        : null;
                    var layout = FreeSpaceManager.Core.Charts.SunburstLayout.Build(source, focus, mode, coloring: coloring);
                    stopwatch.Stop();
                    times.Add(stopwatch.Elapsed.TotalMilliseconds);
                    segments = layout.Count;
                }

                Console.WriteLine($"Sunburst layout {label}: median {Median(times):F1} ms, max {times.Max():F1} ms, {segments:N0} segments ({runs} runs)");
            }
        }

        public static int Generate(Options o)
        {
            var spec = DatasetSpec.Create(o.RequireTarget(), o.Seed);
            var (logical, allocated, mft) = spec.Estimate();
            int maxDepth = spec.Dirs.Max(d => d.Depth);
            Console.WriteLine($"Dataset {spec.Kind}, seed {spec.Seed}: {spec.Files.Length:N0} files, {spec.Dirs.Length - 1:N0} dirs, max depth {maxDepth}");
            Console.WriteLine($"  logical {Gb(logical)}, on disk ≈ {Gb(allocated)} + MFT growth ≈ {Gb(mft)} (MFT does not shrink after deletion)");
            Console.WriteLine($"  free on {Path.GetPathRoot(Path.GetTempPath())}: {Gb(new DriveInfo(Path.GetTempPath()).AvailableFreeSpace)}");
            if (o.DryRun)
            {
                return 0;
            }

            string root = Dataset.NewRoot();
            Console.WriteLine($"Writing to {root}");
            Dataset.Write(spec, root, o.Parallelism ?? 8);
            Console.WriteLine($"DATASET {root}");
            return 0;
        }

        public static int Clean(Options o)
        {
            Dataset.Delete(o.RequireTarget());
            return 0;
        }

        private static async Task<ScanResult> ScanOnceAsync(string path, ScanOptions options) =>
            await new ApiScanner().ScanAsync(new ScanTarget(path), options, null, CancellationToken.None).ConfigureAwait(false);

        private static void PrintRun(string label, ScanResult r)
        {
            var root = r.Tree.GetInfo(r.Tree.Root);
            var s = r.Statistics;
            Console.WriteLine(
                $"{label}: {r.Elapsed.TotalSeconds,7:F2} s  files {s.Files:N0}  dirs {s.Directories:N0}  logical {Gb(root.Logical)}  on disk {Gb(root.Allocated)}  " +
                $"aggregation {s.CompleteElapsed.TotalMilliseconds:F0} ms  threads {s.Parallelism}  errors {r.ErrorCount:N0}  " +
                $"link probes {s.HardLinkProbes:N0} ({s.HardLinkMethodUsed?.ToString() ?? "off"})  hard-linked {s.HardLinkedFiles:N0}  " +
                $"links not followed {s.ReparseLinksNotFollowed:N0}  cloud {s.CloudFiles:N0}  WOF refined {s.AllocationRefined:N0} (extra probes {s.AllocationProbes:N0})");
        }

        private static NodeId Find(FileTree tree, string relative)
        {
            var node = tree.Root;
            foreach (string part in relative.Split('\\', StringSplitOptions.RemoveEmptyEntries))
            {
                var next = NodeId.None;
                foreach (var child in tree.GetChildren(node))
                {
                    if (tree.GetName(child).Equals(part, StringComparison.OrdinalIgnoreCase))
                    {
                        next = child;
                        break;
                    }
                }

                if (next.IsNone)
                {
                    return NodeId.None;
                }

                node = next;
            }

            return node;
        }

        private static void PrintGcHeap()
        {
            var gc = GC.GetGCMemoryInfo(GCKind.FullBlocking);
            Console.WriteLine($"GC: managed live {Mb(GC.GetTotalMemory(forceFullCollection: false))}, heap {Mb(gc.HeapSizeBytes)}, committed {Mb(gc.TotalCommittedBytes)}, fragmented {Mb(gc.FragmentedBytes)}, server GC {System.Runtime.GCSettings.IsServerGC}");
        }

        private static long PrivateBytesAfterGc()
        {
            // Full GC; Aggressive also returns free committed memory to the OS (otherwise Private Bytes
            // keeps the temporary allocations of the scan and previous runs).
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            using var process = Process.GetCurrentProcess();
            return process.PrivateMemorySize64;
        }

        /// <summary>The first-level folder with the most files (the root if there is none) and that count.</summary>
        private static (NodeId Folder, int Files) BiggestFirstLevelFolder(FileTree tree)
        {
            NodeId deep = tree.Root;
            int most = -1;
            foreach (var child in tree.GetChildren(tree.Root))
            {
                var info = tree.GetInfo(child);
                if (info.IsDirectory && info.FileCount > most)
                {
                    (deep, most) = (child, info.FileCount);
                }
            }

            return (deep, most);
        }

        /// <summary>The size mode the tree's children are not sorted by.</summary>
        private static SizeMode OtherMode(FileTree tree) => tree.SortMode == SizeMode.Allocated ? SizeMode.Logical : SizeMode.Allocated;

        private static double Median(List<double> values)
        {
            if (values.Count == 0)
            {
                return double.NaN;
            }

            var sorted = values.Order().ToArray();
            return sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[(sorted.Length / 2) - 1] + sorted[sorted.Length / 2]) / 2;
        }

        private static string Mb(long bytes) => $"{bytes / 1024.0 / 1024.0:F1} MB";

        private static string Gb(long bytes) => $"{bytes / 1024.0 / 1024.0 / 1024.0:F2} GB";
    }
}
