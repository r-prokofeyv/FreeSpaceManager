namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// The test's own folder <c>FsmCheck-&lt;GUID&gt;</c> (AGENTS.md): in <c>%TEMP%</c>, or in the root of a drive the owner allowed
/// (<c>FSM_USB_DRIVE</c>, owner 2026-12-06). Every object in it is named <c>Fsm-&lt;GUID&gt;</c>, so that even a defect can put only
/// the test's own objects into the Recycle Bin. The folder is removed in <see cref="Dispose"/>.
/// </summary>
internal sealed class TestFolder : IDisposable
{
    private readonly List<FileStream> _locks = [];

    private TestFolder(string path)
    {
        LocalPath = path;
        Directory.CreateDirectory(path);
    }

    /// <summary>Full local path, e.g. <c>C:\Users\…\Temp\FsmCheck-…</c>.</summary>
    public string LocalPath { get; }

    /// <summary>Folder name: what the app shows for the scan root.</summary>
    public string Name => Path.GetFileName(LocalPath);

    /// <summary>The same folder through the administrative share <c>\\localhost\C$\…</c>: a path without a Recycle Bin.</summary>
    public string UncPath => @"\\localhost\" + LocalPath[0] + "$" + LocalPath[2..];

    public static TestFolder InTemp() => new(Path.Combine(Path.GetTempPath(), "FsmCheck-" + Guid.NewGuid().ToString("D")));

    /// <summary>A folder in the root of <paramref name="drive"/> (e.g. <c>D:</c>).</summary>
    public static TestFolder OnDrive(string drive) => new(Path.Combine(drive.TrimEnd('\\') + @"\", "FsmCheck-" + Guid.NewGuid().ToString("D")));

    /// <summary>A unique object name; <paramref name="extension"/> with the dot.</summary>
    public static string NewName(string extension = ".bin") => "Fsm-" + Guid.NewGuid().ToString("D") + extension;

    /// <summary>Writes a file of <paramref name="size"/> bytes; <paramref name="relative"/> may include a subfolder.</summary>
    public string AddFile(string relative, int size)
    {
        string path = Path.Combine(LocalPath, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
        return relative;
    }

    public string AddFolder(string relative)
    {
        Directory.CreateDirectory(Path.Combine(LocalPath, relative));
        return relative;
    }

    /// <summary>Holds the test's own file open without sharing: Windows then reports "File In Use".</summary>
    public void Lock(string relative) => _locks.Add(new FileStream(Path.Combine(LocalPath, relative), FileMode.Open, FileAccess.Read, FileShare.None));

    public void ReleaseLocks()
    {
        _locks.ForEach(l => l.Dispose());
        _locks.Clear();
    }

    public bool FileExists(string relative) => File.Exists(Path.Combine(LocalPath, relative));

    public bool FolderExists(string relative) => Directory.Exists(Path.Combine(LocalPath, relative));

    /// <summary>Files left on disk, the folder's subfolders included.</summary>
    public int CountFiles() => Directory.GetFiles(LocalPath, "*", SearchOption.AllDirectories).Length;

    public void Dispose()
    {
        ReleaseLocks();

        // An antivirus/indexer may briefly hold just-written files; a removed drive leaves the folder (reported by the test).
        for (int attempt = 1; Directory.Exists(LocalPath); attempt++)
        {
            try
            {
                Directory.Delete(LocalPath, recursive: true);
            }
            catch (Exception ex) when (attempt < 20 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }
}
