using System.Runtime.InteropServices;

using FreeSpaceManager.Windows.Interop;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;

namespace FreeSpaceManager.Windows.Scanning;

/// <summary>Запись каталога, прочитанная пакетно (имя — в <see cref="DirectoryReader.Names"/>).</summary>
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
/// Пакетное чтение каталога: <c>CreateFileW(FILE_LIST_DIRECTORY | SYNCHRONIZE)</c> +
/// <c>GetFileInformationByHandleEx(FileIdExtdDirectoryInfo)</c>, буфер 64 КБ (03 §5.2).
/// Fallback — <c>FileIdBothDirectoryInfo</c> (без тега reparse). Файлы не открываются.
/// Экземпляр — на рабочий поток.
/// </summary>
internal sealed unsafe class DirectoryReader : IDisposable
{
    private const int BufferSize = 64 * 1024;

    private byte* _buffer = (byte*)NativeMemory.AlignedAlloc(BufferSize, 8);
    private bool _useExtended = true;
    private char[] _names = new char[16 * 1024];

    public List<RawEntry> Entries { get; } = new(256);

    /// <summary>Теги reparse известны (последнее чтение шло через FileIdExtdDirectoryInfo).</summary>
    public bool TagsKnown { get; private set; } = true;

    public ReadOnlySpan<char> Names => _names;

    public ReadOnlySpan<char> NameOf(in RawEntry entry) => _names.AsSpan(entry.NameStart, entry.NameLength);

    /// <summary>Читает каталог целиком. Возвращает код Win32 (0 — успех); прочитанное до ошибки остаётся в <see cref="Entries"/>.</summary>
    /// <param name="extendedPath">Путь с префиксом <c>\\?\</c>.</param>
    /// <param name="followRootReparse">Открыть с переходом по reparse-точке (только корень скана).</param>
    public int Read(string extendedPath, bool followRootReparse, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_buffer == null, this);
        Entries.Clear();
        int namesUsed = 0;

        var flags = FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS;
        if (!followRootReparse)
        {
            flags |= FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT;
        }

        HANDLE handle;
        fixed (char* path = extendedPath)
        {
            handle = PInvoke.CreateFile(
                path,
                (uint)(FILE_ACCESS_RIGHTS.FILE_LIST_DIRECTORY | FILE_ACCESS_RIGHTS.SYNCHRONIZE),
                FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE,
                null,
                FILE_CREATION_DISPOSITION.OPEN_EXISTING,
                flags,
                default);
        }

        if ((nint)handle.Value == -1)
        {
            return Marshal.GetLastPInvokeError();
        }

        try
        {
            bool extended = _useExtended;
            bool first = true;
            while (true)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return Win32Error.Cancelled;
                }

                var infoClass = (extended, first) switch
                {
                    (true, true) => FILE_INFO_BY_HANDLE_CLASS.FileIdExtdDirectoryRestartInfo,
                    (true, false) => FILE_INFO_BY_HANDLE_CLASS.FileIdExtdDirectoryInfo,
                    (false, true) => FILE_INFO_BY_HANDLE_CLASS.FileIdBothDirectoryRestartInfo,
                    _ => FILE_INFO_BY_HANDLE_CLASS.FileIdBothDirectoryInfo,
                };

                if (!PInvoke.GetFileInformationByHandleEx(handle, infoClass, _buffer, BufferSize))
                {
                    int error = Marshal.GetLastPInvokeError();
                    if (error == Win32Error.NoMoreFiles)
                    {
                        break;
                    }

                    if (extended && first && Win32Error.IsUnsupportedClass(error))
                    {
                        _useExtended = extended = false;
                        continue;
                    }

                    return error;
                }

                first = false;
                TagsKnown = extended;
                namesUsed = extended ? ParseExtended(namesUsed) : ParseBoth(namesUsed);
            }
        }
        finally
        {
            PInvoke.CloseHandle(handle);
        }

        return Win32Error.Success;
    }

    public void Dispose()
    {
        if (_buffer != null)
        {
            NativeMemory.AlignedFree(_buffer);
            _buffer = null;
        }
    }

    private static bool IsDotEntry(char* name, int length) =>
        (length == 1 && name[0] == '.') || (length == 2 && name[0] == '.' && name[1] == '.');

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
