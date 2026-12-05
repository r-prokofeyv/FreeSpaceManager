using System.Runtime.InteropServices;

using FreeSpaceManager.Windows.Interop;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;

namespace FreeSpaceManager.Windows.Scanning;

/// <summary>A directory entry read in a batch (the name is in <see cref="DirectoryReader.Names"/>).</summary>
internal struct RawEntry
{
    public int NameStart;
    public int NameLength;
    public uint Attributes;
    public uint ReparseTag;
    public long EndOfFile;
    public long AllocationSize;
    public long LastWrite;
    public UInt128 FileId;
    public uint LinkCount;
}

/// <summary>
/// Batched directory read: <c>CreateFileW(FILE_LIST_DIRECTORY | SYNCHRONIZE)</c> +
/// <c>GetFileInformationByHandleEx(FileIdExtdDirectoryInfo)</c>, 64 KB buffer (ARC-06).
/// Fallback is <c>FileIdBothDirectoryInfo</c> (no reparse tag). Files are not opened.
/// One instance per worker thread.
/// </summary>
internal sealed unsafe class DirectoryReader : IDisposable
{
    private const int BufferSize = 64 * 1024;

    private byte* _buffer = (byte*)NativeMemory.AlignedAlloc(BufferSize, 8);
    private bool _useExtended = true;
    private char[] _names = new char[16 * 1024];

    public List<RawEntry> Entries { get; } = new(256);

    /// <summary>Reparse tags are known (the last read used FileIdExtdDirectoryInfo).</summary>
    public bool TagsKnown { get; private set; } = true;

    public ReadOnlySpan<char> Names => _names;

    public ReadOnlySpan<char> NameOf(in RawEntry entry) => _names.AsSpan(entry.NameStart, entry.NameLength);

    /// <summary>Reads the whole directory. Returns a Win32 code (0 means success); entries read before an error stay in <see cref="Entries"/>.</summary>
    /// <param name="extendedPath">Path with the <c>\\?\</c> prefix.</param>
    /// <param name="followRootReparse">Open following the reparse point (scan root only).</param>
    public int Read(string extendedPath, bool followRootReparse, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_buffer == null, this);
        Entries.Clear();

        var handle = OpenDirectory(extendedPath, followRootReparse);
        if ((nint)handle.Value == -1)
        {
            return Marshal.GetLastPInvokeError();
        }

        try
        {
            return ReadBatches(handle, cancellationToken);
        }
        finally
        {
            PInvoke.CloseHandle(handle);
        }
    }

    private static HANDLE OpenDirectory(string extendedPath, bool followRootReparse)
    {
        var flags = FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS;
        if (!followRootReparse)
        {
            flags |= FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT;
        }

        fixed (char* path = extendedPath)
        {
            return PInvoke.CreateFile(
                path,
                (uint)(FILE_ACCESS_RIGHTS.FILE_LIST_DIRECTORY | FILE_ACCESS_RIGHTS.SYNCHRONIZE),
                FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE,
                null,
                FILE_CREATION_DISPOSITION.OPEN_EXISTING,
                flags,
                default);
        }
    }

    private int ReadBatches(HANDLE handle, CancellationToken cancellationToken)
    {
        int namesUsed = 0;
        bool extended = _useExtended;
        bool first = true;
        while (true)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Win32Error.Cancelled;
            }

            if (PInvoke.GetFileInformationByHandleEx(handle, InfoClass(extended, first), _buffer, BufferSize))
            {
                first = false;
                TagsKnown = extended;
                namesUsed = extended ? ParseExtended(namesUsed) : ParseBoth(namesUsed);
                continue;
            }

            int error = Marshal.GetLastPInvokeError();
            if (error == Win32Error.NoMoreFiles)
            {
                return Win32Error.Success;
            }

            if (!extended || !first || !Win32Error.IsUnsupportedClass(error))
            {
                return error;
            }

            _useExtended = extended = false;
        }
    }

    private static FILE_INFO_BY_HANDLE_CLASS InfoClass(bool extended, bool restart) => (extended, restart) switch
    {
        (true, true) => FILE_INFO_BY_HANDLE_CLASS.FileIdExtdDirectoryRestartInfo,
        (true, false) => FILE_INFO_BY_HANDLE_CLASS.FileIdExtdDirectoryInfo,
        (false, true) => FILE_INFO_BY_HANDLE_CLASS.FileIdBothDirectoryRestartInfo,
        _ => FILE_INFO_BY_HANDLE_CLASS.FileIdBothDirectoryInfo,
    };

    public void Dispose()
    {
        if (_buffer != null)
        {
            NativeMemory.AlignedFree(_buffer);
            _buffer = null;
        }
    }

    private static bool IsDotEntry(char* name, int length) =>
        length is 1 or 2 && name[0] == '.' && name[length - 1] == '.';

    private int ParseExtended(int namesUsed)
    {
        uint offset = 0;
        while (true)
        {
            var e = (FILE_ID_EXTD_DIR_INFO*)(_buffer + offset);
            char* name = (char*)&e->FileName;
            int length = (int)(e->FileNameLength / 2);
            if (!IsDotEntry(name, length))
            {
                namesUsed = AppendName(name, length, namesUsed, out int start);
                Entries.Add(new RawEntry
                {
                    NameStart = start,
                    NameLength = length,
                    Attributes = e->FileAttributes,
                    ReparseTag = e->ReparsePointTag,
                    EndOfFile = e->EndOfFile,
                    AllocationSize = e->AllocationSize,
                    LastWrite = e->LastWriteTime,
                    FileId = *(UInt128*)&e->FileId,
                    LinkCount = 1,
                });
            }

            if (e->NextEntryOffset == 0)
            {
                return namesUsed;
            }

            offset += e->NextEntryOffset;
        }
    }

    private int ParseBoth(int namesUsed)
    {
        uint offset = 0;
        while (true)
        {
            var e = (FILE_ID_BOTH_DIR_INFO*)(_buffer + offset);
            char* name = (char*)&e->FileName;
            int length = (int)(e->FileNameLength / 2);
            if (!IsDotEntry(name, length))
            {
                namesUsed = AppendName(name, length, namesUsed, out int start);
                Entries.Add(new RawEntry
                {
                    NameStart = start,
                    NameLength = length,
                    Attributes = e->FileAttributes,
                    ReparseTag = 0,
                    EndOfFile = e->EndOfFile,
                    AllocationSize = e->AllocationSize,
                    LastWrite = e->LastWriteTime,
                    FileId = (ulong)e->FileId,
                    LinkCount = 1,
                });
            }

            if (e->NextEntryOffset == 0)
            {
                return namesUsed;
            }

            offset += e->NextEntryOffset;
        }
    }

    private int AppendName(char* name, int length, int used, out int start)
    {
        if (used + length > _names.Length)
        {
            Array.Resize(ref _names, Math.Max(_names.Length * 2, used + length));
        }

        new ReadOnlySpan<char>(name, length).CopyTo(_names.AsSpan(used));
        start = used;
        return used + length;
    }
}
