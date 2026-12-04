using System.Diagnostics;
using System.Globalization;

using Microsoft.Win32.SafeHandles;

namespace ScanBench;

/// <summary>
/// Writes the dataset to disk and deletes it. Changes only inside <c>%TEMP%\FsmBench-&lt;GUID&gt;</c> (AGENTS.md).
/// Files are only created and written; never opened for reading.
/// </summary>
internal static class Dataset
{
    private const string Prefix = "FsmBench-";

    public static string NewRoot() => Path.Combine(Path.GetTempPath(), Prefix + Guid.NewGuid().ToString("D"));

    /// <summary>The path is exactly <c>%TEMP%\FsmBench-&lt;GUID&gt;</c>.</summary>
    public static bool IsBenchRoot(string path)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        string? parent = Path.GetDirectoryName(full);
        string name = Path.GetFileName(full);
        return parent is not null
            && string.Equals(parent, temp, StringComparison.OrdinalIgnoreCase)
            && name.StartsWith(Prefix, StringComparison.Ordinal)
            && Guid.TryParseExact(name[Prefix.Length..], "D", out _);
    }

    public static void Write(DatasetSpec spec, string root, int parallelism)
    {
        var stopwatch = Stopwatch.StartNew();
        string[] dirs = spec.BuildDirectoryPaths();
        Directory.CreateDirectory(root);
        for (int i = 1; i < dirs.Length; i++)
        {
            Directory.CreateDirectory(Path.Combine(root, dirs[i]));
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  directories: {dirs.Length - 1:N0} in {stopwatch.Elapsed.TotalSeconds:F1} s"));

        byte[] content = new byte[1024 * 1024];
        Array.Fill(content, (byte)'x');
        long written = 0;
        using var timer = new Timer(
            _ => Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  files: {Volatile.Read(ref written):N0} / {spec.Files.Length:N0}, {stopwatch.Elapsed.TotalSeconds:F0} s")),
            null,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(10));
        Parallel.For(
            0,
            spec.Files.Length,
            new ParallelOptions { MaxDegreeOfParallelism = parallelism },
            j =>
            {
                var f = spec.Files[j];
                string dir = dirs[f.Directory];
                string path = dir.Length == 0 ? Path.Combine(root, f.Name) : Path.Combine(root, dir, f.Name);
                using SafeFileHandle handle = File.OpenHandle(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                if (f.Size > 0)
                {
                    RandomAccess.Write(handle, content.AsSpan(0, f.Size), 0);
                }

                Interlocked.Increment(ref written);
            });
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  files: {spec.Files.Length:N0} in {stopwatch.Elapsed.TotalSeconds:F1} s"));
    }

    /// <summary>Deletes the dataset: only a root of the form <c>%TEMP%\FsmBench-&lt;GUID&gt;</c>.</summary>
    public static void Delete(string root)
    {
        if (!IsBenchRoot(root))
        {
            throw new ArgumentException($"Refusing to delete '{root}': not a %TEMP%\\{Prefix}<GUID> folder.", nameof(root));
        }

        if (!Directory.Exists(root))
        {
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        string[] top = Directory.GetDirectories(root);
        Parallel.ForEach(top, new ParallelOptions { MaxDegreeOfParallelism = 8 }, dir => DeleteWithRetry(dir));
        DeleteWithRetry(root);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Deleted {root} in {stopwatch.Elapsed.TotalSeconds:F1} s"));
    }

    private static void DeleteWithRetry(string directory)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }

                return;
            }
            catch (IOException) when (attempt < 20)
            {
                Thread.Sleep(200);
            }
            catch (UnauthorizedAccessException) when (attempt < 20)
            {
                Thread.Sleep(200);
            }
        }
    }
}
