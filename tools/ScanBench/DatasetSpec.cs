namespace ScanBench;

/// <summary>Directory of the synthetic dataset: parent index (-1 for the root), name, depth.</summary>
internal readonly record struct DirSpec(int Parent, string Name, int Depth);

/// <summary>File of the synthetic dataset: directory index, name, size.</summary>
internal readonly record struct FileSpec(int Directory, string Name, int Size);

/// <summary>
/// Deterministic shape of the ScanBench dataset (02, section NFR-PERF): S is 1M files / 100K folders / depth ≤ 10;
/// L is two S parts with seed and seed + 1 (2M files). The shape depends only on seed.
/// No reparse points or hard links (FR-SCAN-04 AC2).
/// </summary>
internal sealed class DatasetSpec
{
    public const int FilesPerPart = 1_000_000;
    public const int DirsPerPart = 100_000;
    public const int MaxDepth = 10;
    public const int BigFolderFiles = 50_000;

    /// <summary>Files no larger than this size are usually stored resident by NTFS (1 KB MFT record).</summary>
    public const int ResidentEstimate = 700;

    private static readonly string[] Extensions = ["txt", "log", "dll", "png", "jpg", "json", "xml", "cs", "bin", "dat", "mp3", "zip"];

    private DatasetSpec(string kind, int seed, DirSpec[] dirs, FileSpec[] files)
    {
        Kind = kind;
        Seed = seed;
        Dirs = dirs;
        Files = files;
    }

    public string Kind { get; }

    public int Seed { get; }

    /// <summary>Directories; index 0 is the dataset root. A parent always precedes its descendants.</summary>
    public DirSpec[] Dirs { get; }

    public FileSpec[] Files { get; }

    public static DatasetSpec Create(string kind, int seed)
    {
        if (string.Equals(kind, "S", StringComparison.OrdinalIgnoreCase))
        {
            var dirs = new List<DirSpec> { new(-1, string.Empty, 0) };
            var files = new List<FileSpec>(FilesPerPart);
            AddPart(dirs, files, 0, seed);
            return new DatasetSpec("S", seed, [.. dirs], [.. files]);
        }

        if (string.Equals(kind, "L", StringComparison.OrdinalIgnoreCase))
        {
            var dirs = new List<DirSpec> { new(-1, string.Empty, 0) };
            var files = new List<FileSpec>(2 * FilesPerPart);
            dirs.Add(new DirSpec(0, "part1", 1));
            AddPart(dirs, files, 1, seed);
            dirs.Add(new DirSpec(0, "part2", 1));
            AddPart(dirs, files, dirs.Count - 1, seed + 1);
            return new DatasetSpec("L", seed, [.. dirs], [.. files]);
        }

        throw new ArgumentException($"Unknown dataset kind '{kind}' (expected S or L).", nameof(kind));
    }

    /// <summary>An S part under directory <paramref name="root"/>: <see cref="DirsPerPart"/> directories and <see cref="FilesPerPart"/> files.</summary>
    private static void AddPart(List<DirSpec> dirs, List<FileSpec> files, int root, int seed)
    {
        var random = new Random(seed);
        int first = dirs.Count;
        int rootDepth = dirs[root].Depth;
        int maxDepth = rootDepth + MaxDepth;
        for (int i = 0; i < DirsPerPart - 1; i++)
        {
            // Half next to recently created ones (deep chains), half uniformly (wide levels).
            int count = dirs.Count - first;
            int parent = count == 0 ? root
                : random.Next(2) == 0 ? first + random.Next(Math.Max(0, count - 50), count)
                : random.Next(3) == 0 ? root : first + random.Next(count);
            while (dirs[parent].Depth >= maxDepth)
            {
                parent = dirs[parent].Parent;
            }

            dirs.Add(new DirSpec(parent, DirName(i, random), dirs[parent].Depth + 1));
        }

        int partDirs = dirs.Count - first;
        int bigFolder = first + Math.Min(7, partDirs - 1);
        for (int j = 0; j < FilesPerPart; j++)
        {
            int dir = j < BigFolderFiles ? bigFolder
                : random.Next(20) == 0 ? root
                : first + random.Next(partDirs);
            string ext = Extensions[random.Next(Extensions.Length)];
            files.Add(new FileSpec(dir, FormattableString.Invariant($"f{j:x}.{ext}"), FileSize(random)));
        }
    }

    private static string DirName(int i, Random random) => random.Next(50) switch
    {
        0 => FormattableString.Invariant($"папка {i:x}"),
        1 => FormattableString.Invariant($"目录{i:x}"),
        2 => FormattableString.Invariant($"Long folder name number {i:x} with spaces"),
        _ => FormattableString.Invariant($"d{i:x}"),
    };

    /// <summary>70% up to 1 KB, 25% up to 8 KB, 4.9% up to 64 KB, 0.1% up to 1 MB (average ≈ 3.8 KB).</summary>
    private static int FileSize(Random random)
    {
        int bucket = random.Next(1000);
        return bucket < 700 ? random.Next(0, 1024)
            : bucket < 950 ? random.Next(1024, 8 * 1024)
            : bucket < 999 ? random.Next(8 * 1024, 64 * 1024)
            : random.Next(64 * 1024, 1024 * 1024);
    }

    /// <summary>Relative path of a directory (no leading separator; the root is an empty string).</summary>
    public string[] BuildDirectoryPaths()
    {
        var paths = new string[Dirs.Length];
        paths[0] = string.Empty;
        for (int i = 1; i < Dirs.Length; i++)
        {
            var d = Dirs[i];
            paths[i] = d.Parent == 0 ? d.Name : paths[d.Parent] + "\\" + d.Name;
        }

        return paths;
    }

    /// <summary>Space estimate: logical size, "On disk" (4 KB cluster), MFT growth (1 KB per record + directory indexes).</summary>
    public (long Logical, long Allocated, long Mft) Estimate(int cluster = 4096)
    {
        long logical = 0;
        long allocated = 0;
        foreach (var f in Files)
        {
            logical += f.Size;
            if (f.Size > ResidentEstimate)
            {
                allocated += (f.Size + cluster - 1L) / cluster * cluster;
            }
        }

        // MFT records of files and directories + directory index blocks (≈ 100 B per index entry, at least 4 KB per directory with children).
        long records = Files.Length + Dirs.Length;
        long mft = records * 1024;
        long index = Math.Max((long)Files.Length * 100, 0) + (long)Dirs.Length * cluster;
        return (logical, allocated + index, mft);
    }
}
