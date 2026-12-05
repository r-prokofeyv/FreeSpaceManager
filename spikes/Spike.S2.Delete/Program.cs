// Spike S2 (I0). Works ONLY inside %TEMP%\FsmSpike-<GUID>, created by this process.
// At most one file goes to the Recycle Bin: FsmSpike-<GUID>.txt. The Recycle Bin is not emptied, nothing is deleted from it.
// Outcome: docs/decisions.md (ADR-008, ADR-013). Mode --explorer — ExplorerMode.cs (ADR-017).
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

using Spike.S2.Delete;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.UI.Shell;

if (args.Contains("--explorer"))
{
    return ExplorerMode.Run([.. args.Where(a => !a.StartsWith('-'))]);
}

var guid = Guid.NewGuid();
var root = Path.Combine(Path.GetTempPath(), $"FsmSpike-{guid}");
Directory.CreateDirectory(root);
var report = new StringBuilder();
void Log(string line)
{
    Console.WriteLine(line);
    report.AppendLine(line);
}

Log($"S2 spike, root = {root}");
Log($"Apartment of main thread: {Thread.CurrentThread.GetApartmentState()}");

// ---------------------------------------------------------------- A. Enumeration
Log("");
Log("== A. GetFileInformationByHandleEx(FileIdExtdDirectoryInfo) ==");
File.WriteAllBytes(Path.Combine(root, "small.txt"), new byte[100]);
Directory.CreateDirectory(Path.Combine(root, "sub"));
File.WriteAllBytes(Path.Combine(root, "sub", "big.bin"), new byte[1_000_000]);
File.WriteAllText(Path.Combine(root, "юникод файл ✓.txt"), "x");
Directory.CreateDirectory(Path.Combine(root, "empty"));
var longDir = root;
while (longDir.Length < 300)
{
    longDir = Path.Combine(longDir, new string('d', 40));
}

Directory.CreateDirectory(longDir);
File.WriteAllBytes(Path.Combine(longDir, "deep.txt"), new byte[10]);

var listed = new List<DirEntry>();
DirectoryEnumerator.Walk(root, listed);
foreach (var e in listed)
{
    var rel = Path.GetRelativePath(root, e.FullPath);
    Log($"  {(e.IsDirectory ? "D" : "F")} {Shorten(rel),-60} EOF={e.EndOfFile,9} Alloc={e.AllocationSize,9} Attr=0x{e.Attributes:X} Tag=0x{e.ReparseTag:X} FileId={e.FileId:X32}");
}

var fileCount = listed.Count(e => !e.IsDirectory);
var expectedFiles = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Count();
var lengthsMatch = listed.Where(e => !e.IsDirectory).All(e => new FileInfo(e.FullPath).Length == e.EndOfFile);
Log($"  Files: {fileCount} (EnumerateFiles: {expectedFiles}); EndOfFile == FileInfo.Length: {lengthsMatch}; long path (>260) reached: {listed.Any(e => e.FullPath.Length > 260)}");

// ---------------------------------------------------------------- B. Volume Recycle Bin
Log("");
Log("== B. SHQueryRecycleBin ==");
var volumeRoot = Path.GetPathRoot(root)!;
var info = new SHQUERYRBINFO { cbSize = (uint)Unsafe.SizeOf<SHQUERYRBINFO>() };
var hrBin = PInvoke.SHQueryRecycleBin(volumeRoot, ref info);
Log($"  SHQueryRecycleBin({volumeRoot}) = 0x{hrBin.Value:X8} (S_OK => Recycle Bin is available on the volume)");

// ---------------------------------------------------------------- C. IFileOperation
const FILEOPERATION_FLAGS RecycleFlags = FILEOPERATION_FLAGS.FOFX_RECYCLEONDELETE | FILEOPERATION_FLAGS.FOF_NOCONFIRMATION
    | FILEOPERATION_FLAGS.FOF_SILENT | FILEOPERATION_FLAGS.FOF_NOERRORUI | FILEOPERATION_FLAGS.FOF_WANTNUKEWARNING;
const FILEOPERATION_FLAGS PermanentFlags = FILEOPERATION_FLAGS.FOF_NOCONFIRMATION | FILEOPERATION_FLAGS.FOF_SILENT | FILEOPERATION_FLAGS.FOF_NOERRORUI;

string NewFile(string name)
{
    var p = Path.Combine(root, name);
    File.WriteAllText(p, "FreeSpaceManager spike S2 test file");
    return p;
}

void RunScenario(string title, FILEOPERATION_FLAGS flags, string[] paths, Func<string, HRESULT>? veto = null)
{
    Log("");
    Log($"== C. {title} ==");
    foreach (var p in paths)
    {
        // Strict safety check: only files inside our temporary folder.
        if (!Path.GetFullPath(p).StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Refusing to touch path outside spike root: {p}");
        }
    }

    var result = ShellDelete.Run(paths, flags, veto);
    foreach (var line in result.Log)
    {
        Log("  " + Shorten(line.Replace(root, "<root>", StringComparison.OrdinalIgnoreCase)));
    }

    Log($"  PerformOperations = 0x{result.PerformHr.Value:X8}, AnyOperationsAborted = {result.Aborted}");
    Log($"  Visible windows of this process during operation: {(result.Windows.Count == 0 ? "none" : string.Join("; ", result.Windows))}");
    foreach (var p in paths)
    {
        Log($"  exists after: {Path.GetFileName(p)} = {File.Exists(p)}");
    }
}

// C1. Permanently: a regular file.
RunScenario("C1 permanent delete (FOF_NOCONFIRMATION|FOF_SILENT|FOF_NOERRORUI)", PermanentFlags, [NewFile("perm-1.txt")]);

// C2. Permanently: PreDeleteItem veto for the second of three files; different return codes.
HRESULT[] vetoCodes = [HRESULT.E_ABORT, HRESULT.COPYENGINE_E_USER_CANCELLED, HRESULT.E_FAIL, (HRESULT)unchecked((int)0x800704C7)];
foreach (var code in vetoCodes)
{
    var files = new[] { NewFile($"veto-{code.Value:X8}-1.txt"), NewFile($"veto-{code.Value:X8}-2.txt"), NewFile($"veto-{code.Value:X8}-3.txt") };
    RunScenario($"C2 permanent, PreDeleteItem veto of 2nd file with 0x{code.Value:X8}", PermanentFlags, files,
        p => p.EndsWith("-2.txt", StringComparison.OrdinalIgnoreCase) ? code : HRESULT.S_OK);
}

// C3. Permanently: file in use (opened without sharing); check that no error dialog appears.
var locked = NewFile("locked.txt");
using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
{
    RunScenario("C3 permanent, file locked by another handle", PermanentFlags, [locked]);
}

// --no-recycle: repeated runs (e.g. a trimmed build) do not touch the Recycle Bin.
if (args.Contains("--no-recycle"))
{
    Log("");
    Log("C4/C5 skipped (--no-recycle): Recycle Bin is not touched.");
}
else
{
    // C4. To the Recycle Bin with a veto (the only object is our FsmSpike-<GUID>.txt): the object must stay in place.
    var binFile = NewFile($"FsmSpike-{guid}.txt");
    RunScenario("C4 recycle flags, PreDeleteItem veto (E_ABORT) of the only item", RecycleFlags, [binFile], _ => HRESULT.E_ABORT);

    // C5. To the Recycle Bin: the same file (if it is still in place).
    if (File.Exists(binFile))
    {
        RunScenario("C5 recycle (FOFX_RECYCLEONDELETE|FOF_NOCONFIRMATION|FOF_SILENT|FOF_NOERRORUI|FOF_WANTNUKEWARNING)", RecycleFlags, [binFile]);
    }

    Log("");
    Log($"Recycle Bin now contains the spike file: {Path.GetFileName(binFile)} (original location {binFile}) — if C5 moved it.");
}

var reportPath = Path.Combine(Environment.CurrentDirectory, $"s2-report-{guid}.txt");
File.WriteAllText(reportPath, report.ToString());
Console.WriteLine($"Report: {reportPath}");

// Delete only our own temporary folder.
Directory.Delete(root, recursive: true);
Console.WriteLine($"Removed {root}");
return 0;

static string Shorten(string s) => s.Length <= 120 ? s : s[..50] + "…" + s[^60..];

namespace Spike.S2.Delete
{
    internal sealed record DirEntry(string FullPath, bool IsDirectory, long EndOfFile, long AllocationSize, uint Attributes, uint ReparseTag, UInt128 FileId);

    internal static class DirectoryEnumerator
    {
        private const uint FileListDirectory = 0x0001;
        private const uint Synchronize = 0x00100000;
        private const int ErrorNoMoreFiles = 18;

        public static unsafe void Walk(string directory, List<DirEntry> output)
        {
            using var handle = PInvoke.CreateFile(
                @"\\?\" + directory,
                FileListDirectory | Synchronize,
                FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE,
                null,
                FILE_CREATION_DISPOSITION.OPEN_EXISTING,
                FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT,
                null);
            if (handle.IsInvalid)
            {
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError(), directory);
            }

            var buffer = new byte[64 * 1024];
            var infoClass = FILE_INFO_BY_HANDLE_CLASS.FileIdExtdDirectoryRestartInfo;
            var subdirs = new List<string>();
            while (true)
            {
                if (!PInvoke.GetFileInformationByHandleEx(handle, infoClass, buffer))
                {
                    var error = Marshal.GetLastPInvokeError();
                    if (error == ErrorNoMoreFiles)
                    {
                        break;
                    }

                    throw new System.ComponentModel.Win32Exception(error, directory);
                }

                infoClass = FILE_INFO_BY_HANDLE_CLASS.FileIdExtdDirectoryInfo;
                fixed (byte* start = buffer)
                {
                    var offset = 0u;
                    while (true)
                    {
                        var e = (FILE_ID_EXTD_DIR_INFO*)(start + offset);
                        var name = new string((char*)&e->FileName, 0, (int)(e->FileNameLength / 2));
                        if (name is not "." and not "..")
                        {
                            var isDir = (e->FileAttributes & (uint)FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_DIRECTORY) != 0;
                            var full = Path.Combine(directory, name);
                            output.Add(new DirEntry(full, isDir, e->EndOfFile, e->AllocationSize, e->FileAttributes, e->ReparsePointTag, *(UInt128*)&e->FileId));
                            if (isDir && e->ReparsePointTag == 0)
                            {
                                subdirs.Add(full);
                            }
                        }

                        if (e->NextEntryOffset == 0)
                        {
                            break;
                        }

                        offset += e->NextEntryOffset;
                    }
                }
            }

            foreach (var d in subdirs)
            {
                Walk(d, output);
            }
        }
    }

    internal sealed record ShellDeleteResult(HRESULT PerformHr, bool Aborted, IReadOnlyList<string> Log, IReadOnlyList<string> Windows);

    /// <summary>IFileOperation on a dedicated STA thread (ARC-11).</summary>
    internal static class ShellDelete
    {
        public static ShellDeleteResult Run(string[] paths, FILEOPERATION_FLAGS flags, Func<string, HRESULT>? veto)
        {
            ShellDeleteResult? result = null;
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    result = RunOnSta(paths, flags, veto);
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure is not null)
            {
                throw new InvalidOperationException("Shell operation failed", failure);
            }

            return result!;
        }

        private static ShellDeleteResult RunOnSta(string[] paths, FILEOPERATION_FLAGS flags, Func<string, HRESULT>? veto)
        {
            var log = new List<string> { $"thread apartment = {Thread.CurrentThread.GetApartmentState()}" };
            var sink = new ProgressSink(log, veto);
            var op = FileOperation.CreateInstance<IFileOperation>();
            op.SetOperationFlags(flags).ThrowOnFailure();
            op.Advise(sink, out var cookie).ThrowOnFailure();
            foreach (var p in paths)
            {
                PInvoke.SHCreateItemFromParsingName<IShellItem>(p, null, out var item).ThrowOnFailure();
                op.DeleteItem(item, null!).ThrowOnFailure();
            }

            using var watcher = new WindowWatcher();
            var hr = op.PerformOperations();
            watcher.Stop();
            op.GetAnyOperationsAborted(out var aborted);
            op.Unadvise(cookie);
            return new ShellDeleteResult(hr, aborted, log, WindowWatcher.Seen);
        }
    }

    [System.Runtime.InteropServices.Marshalling.GeneratedComClass]
    internal sealed partial class ProgressSink(List<string> log, Func<string, HRESULT>? veto) : IFileOperationProgressSink
    {
        public HRESULT StartOperations()
        {
            log.Add("StartOperations");
            return HRESULT.S_OK;
        }

        public HRESULT FinishOperations(HRESULT hrResult)
        {
            log.Add($"FinishOperations hr=0x{hrResult.Value:X8}");
            return HRESULT.S_OK;
        }

        public HRESULT PreDeleteItem(uint dwFlags, IShellItem psiItem)
        {
            var path = PathOf(psiItem);
            var recycle = (dwFlags & (uint)_TRANSFER_SOURCE_FLAGS.TSF_DELETE_RECYCLE_IF_POSSIBLE) != 0;
            var answer = veto?.Invoke(path) ?? HRESULT.S_OK;
            log.Add($"PreDeleteItem flags=0x{dwFlags:X} TSF_DELETE_RECYCLE_IF_POSSIBLE={recycle} item={path} -> return 0x{answer.Value:X8}");
            return answer;
        }

        public HRESULT PostDeleteItem(uint dwFlags, IShellItem psiItem, HRESULT hrDelete, IShellItem psiNewlyCreated)
        {
            var created = psiNewlyCreated is null ? "null" : PathOf(psiNewlyCreated);
            var verdict = hrDelete.Failed ? "FAILED" : psiNewlyCreated is null ? "DESTROYED (permanent)" : "MOVED to Recycle Bin";
            log.Add($"PostDeleteItem flags=0x{dwFlags:X} hrDelete=0x{hrDelete.Value:X8} psiNewlyCreated={created} => {verdict}");
            return HRESULT.S_OK;
        }

        public HRESULT UpdateProgress(uint iWorkTotal, uint iWorkSoFar) => HRESULT.S_OK;

        public HRESULT ResetTimer() => HRESULT.S_OK;

        public HRESULT PauseTimer() => HRESULT.S_OK;

        public HRESULT ResumeTimer() => HRESULT.S_OK;

        public unsafe HRESULT PreRenameItem(uint dwFlags, IShellItem psiItem, PCWSTR pszNewName) => HRESULT.S_OK;

        public unsafe HRESULT PostRenameItem(uint dwFlags, IShellItem psiItem, PCWSTR pszNewName, HRESULT hrRename, IShellItem psiNewlyCreated) => HRESULT.S_OK;

        public unsafe HRESULT PreMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName) => HRESULT.S_OK;

        public unsafe HRESULT PostMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName, HRESULT hrMove, IShellItem psiNewlyCreated) => HRESULT.S_OK;

        public unsafe HRESULT PreCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName) => HRESULT.S_OK;

        public unsafe HRESULT PostCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName, HRESULT hrCopy, IShellItem psiNewlyCreated) => HRESULT.S_OK;

        public unsafe HRESULT PreNewItem(uint dwFlags, IShellItem psiDestinationFolder, PCWSTR pszNewName) => HRESULT.S_OK;

        public unsafe HRESULT PostNewItem(uint dwFlags, IShellItem psiDestinationFolder, PCWSTR pszNewName, PCWSTR pszTemplateName, uint dwFileAttributes, HRESULT hrNew, IShellItem psiNewItem) => HRESULT.S_OK;

        private static unsafe string PathOf(IShellItem item)
        {
            try
            {
                item.GetDisplayName(SIGDN.SIGDN_FILESYSPATH, out var name);
                try
                {
                    return name.ToString();
                }
                finally
                {
                    Marshal.FreeCoTaskMem((nint)name.Value);
                }
            }
            catch (COMException ex)
            {
                return $"<no path: 0x{ex.HResult:X8}>";
            }
        }
    }

    /// <summary>Enumerates visible top-level windows of the current process in the background (looking for shell dialogs).</summary>
    internal sealed class WindowWatcher : IDisposable
    {
        private static readonly HashSet<string> Found = [];
        private static readonly Lock Gate = new();
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _task;

        public WindowWatcher()
        {
            lock (Gate)
            {
                Found.Clear();
            }

            _task = Task.Run(async () =>
            {
                while (!_cts.IsCancellationRequested)
                {
                    Scan();
                    await Task.Delay(10).ConfigureAwait(false);
                }
            });
        }

        public static List<string> Seen
        {
            get
            {
                lock (Gate)
                {
                    return [.. Found];
                }
            }
        }

        public void Stop()
        {
            _cts.Cancel();
            _task.Wait();
            Scan();
        }

        public void Dispose() => _cts.Dispose();

        private static unsafe void Scan() => PInvoke.EnumWindows(&EnumProc, default);

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
        private static BOOL EnumProc(HWND hwnd, LPARAM lParam)
        {
            PInvoke.GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == (uint)Environment.ProcessId && PInvoke.IsWindowVisible(hwnd))
            {
                Span<char> cls = stackalloc char[256];
                Span<char> text = stackalloc char[256];
                var clsLen = PInvoke.GetClassName(hwnd, cls);
                var textLen = PInvoke.GetWindowText(hwnd, text);
                lock (Gate)
                {
                    Found.Add($"class='{cls[..clsLen]}' title='{text[..textLen]}'");
                }
            }

            return true;
        }
    }
}
