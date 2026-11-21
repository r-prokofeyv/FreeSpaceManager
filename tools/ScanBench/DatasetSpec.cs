namespace ScanBench;

/// <summary>Каталог синтетического датасета: индекс родителя (-1 у корня), имя, глубина.</summary>
internal readonly record struct DirSpec(int Parent, string Name, int Depth);

/// <summary>Файл синтетического датасета: индекс каталога, имя, размер.</summary>
internal readonly record struct FileSpec(int Directory, string Name, int Size);

/// <summary>
/// Детерминированная форма датасета ScanBench (02, раздел NFR-PERF): S — 1 млн файлов / 100 тыс. папок / глубина ≤ 10;
/// L — две части S с seed и seed + 1 (2 млн файлов). Форма зависит только от seed.
/// Без reparse-точек и жёстких ссылок (FR-SCAN-04 КП2).
/// </summary>
internal sealed class DatasetSpec
{
    public const int FilesPerPart = 1_000_000;
    public const int DirsPerPart = 100_000;
    public const int MaxDepth = 10;
    public const int BigFolderFiles = 50_000;

    /// <summary>Файлы не больше этого размера NTFS (запись MFT 1 КБ) обычно хранит резидентно.</summary>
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

    /// <summary>Каталоги; индекс 0 — корень датасета. Родитель всегда раньше потомка.</summary>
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

    /// <summary>Часть S под каталогом <paramref name="root"/>: <see cref="DirsPerPart"/> каталогов и <see cref="FilesPerPart"/> файлов.</summary>
    private static void AddPart(List<DirSpec> dirs, List<FileSpec> files, int root, int seed)
    {
        var random = new Random(seed);
        int first = dirs.Count;
        int rootDepth = dirs[root].Depth;
        int maxDepth = rootDepth + MaxDepth;
        for (int i = 0; i < DirsPerPart - 1; i++)
        {
            // Половина — рядом с недавно созданными (глубокие цепочки), половина — равномерно (широкие уровни).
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

    /// <summary>70% — до 1 КБ, 25% — до 8 КБ, 4,9% — до 64 КБ, 0,1% — до 1 МБ (средний ≈ 3,8 КБ).</summary>
    private static int FileSize(Random random)
    {
        int bucket = random.Next(1000);
        return bucket < 700 ? random.Next(0, 1024)
            : bucket < 950 ? random.Next(1024, 8 * 1024)
            : bucket < 999 ? random.Next(8 * 1024, 64 * 1024)
            : random.Next(64 * 1024, 1024 * 1024);
    }

    /// <summary>Относительный путь каталога (без ведущего разделителя; корень — пустая строка).</summary>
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

    /// <summary>Оценка места: логический размер, «на диске» (кластер 4 КБ), рост MFT (1 КБ на запись + индексы каталогов).</summary>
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

        // Записи MFT файлов и каталогов + индексные блоки каталогов (≈ 100 Б на запись индекса, минимум 4 КБ на каталог с потомками).
        long records = Files.Length + Dirs.Length;
        long mft = records * 1024;
        long index = Math.Max((long)Files.Length * 100, 0) + (long)Dirs.Length * cluster;
        return (logical, allocated + index, mft);
    }
}
