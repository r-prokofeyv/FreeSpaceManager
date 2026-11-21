using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Scanning;

/// <summary>Что делать с записью каталога.</summary>
public enum EntryDisposition
{
    /// <summary>Файл — лист; размеры из записи каталога.</summary>
    FileLeaf = 0,

    /// <summary>Каталог — обходить.</summary>
    Traverse = 1,

    /// <summary>Каталог-ссылка (суррогат имени) — не обходить; лист 0 Б.</summary>
    LinkNotFollowed = 2,

    /// <summary>Незагруженный облачный каталог при включённой настройке — лист с неизвестным размером.</summary>
    CloudNotLoaded = 3,
}

/// <summary>Известные теги reparse-точек (ntifs.h / winnt.h).</summary>
public static class ReparseTags
{
    public const uint MountPoint = 0xA0000003;
    public const uint Symlink = 0xA000000C;
    public const uint Dedup = 0x80000013;
    public const uint Nfs = 0x80000014;
    public const uint Wof = 0x80000017;
    public const uint Wci = 0x80000018;
    public const uint Cloud = 0x9000001A;
    public const uint Cloud3 = 0x9000301A;
    public const uint CloudMask = 0x9000F01A;
    public const uint AppExecLink = 0x8000001B;
    public const uint Projfs = 0x9000001C;
    public const uint LxSymlink = 0xA000001D;
    public const uint AfUnix = 0x80000023;
    public const uint OneDrive = 0x80000021;

    /// <summary><c>IsReparseTagNameSurrogate</c>: бит 29.</summary>
    public static bool IsNameSurrogate(uint tag) => (tag & 0x20000000) != 0;

    /// <summary>IO_REPARSE_TAG_CLOUD и CLOUD_1…CLOUD_F (0x9000x01A).</summary>
    public static bool IsCloud(uint tag) => (tag & 0xFFFF0FFF) == Cloud;
}

/// <summary>
/// Таблица обхода reparse-точек и облачных объектов — 03 §5.2 (FR-SCAN-06, FR-SCAN-07, ADR-014). Чистые функции.
/// </summary>
public static class ReparsePolicy
{
    /// <summary>Решение по записи каталога.</summary>
    /// <param name="attributes">FILE_ATTRIBUTE_* записи.</param>
    /// <param name="reparseTag">Тег из записи каталога (0 — нет или неизвестен).</param>
    /// <param name="tagKnown">Тег получен (FileIdExtdDirectoryInfo); при fallback без тега reparse-каталоги не обходятся.</param>
    /// <param name="doNotExpandNotLoadedCloud">Настройка «Не раскрывать незагруженные облачные папки».</param>
    public static EntryDisposition Classify(uint attributes, uint reparseTag, bool tagKnown, bool doNotExpandNotLoadedCloud)
    {
        bool isDirectory = (attributes & FileAttributeBits.Directory) != 0;
        if (!isDirectory)
        {
            return EntryDisposition.FileLeaf;
        }

        bool isReparse = (attributes & FileAttributeBits.ReparsePoint) != 0;
        if (isReparse)
        {
            if (!tagKnown || IsNameSurrogateDirectory(reparseTag))
            {
                return EntryDisposition.LinkNotFollowed;
            }
        }

        if (doNotExpandNotLoadedCloud && (attributes & FileAttributeBits.RecallOnDataAccess) != 0)
        {
            return EntryDisposition.CloudNotLoaded;
        }

        return EntryDisposition.Traverse;
    }

    /// <summary>Облачный объект: облачный тег или атрибуты RECALL_*/OFFLINE.</summary>
    public static bool IsCloud(uint attributes, uint reparseTag) =>
        ((attributes & FileAttributeBits.ReparsePoint) != 0 && ReparseTags.IsCloud(reparseTag))
        || (attributes & FileAttributeBits.NeverOpenMask) != 0;

    /// <summary>
    /// Можно ли открыть файл (только FILE_READ_ATTRIBUTES / по имени) для подсчёта жёстких ссылок:
    /// только обычные файлы — не каталоги, не reparse-точки, не облачные (FR-SCAN-07, 03 §5.2).
    /// </summary>
    public static bool MayQueryLinkCount(uint attributes) =>
        (attributes & (FileAttributeBits.Directory | FileAttributeBits.ReparsePoint | FileAttributeBits.NeverOpenMask)) == 0;

    /// <summary>
    /// Предел резидентных данных: файл не больше этого размера может храниться целиком в записи MFT
    /// (размер на диске 0 — корректно). Для записей MFT 1 КБ (по умолчанию NTFS).
    /// </summary>
    public const long ResidentDataLimit = 1024;

    /// <summary>
    /// Размер на диске из записи каталога подозрителен и требует уточнения отдельным запросом (решение владельца
    /// по I1, «вариант B»): у WOF-сжатых файлов <c>wof.sys</c> скрывает reparse-точку, и перечисление отдаёт
    /// AllocationSize = 0, хотя данные занимают кластеры. Запрашивать можно только обычные локальные файлы
    /// (<see cref="MayQueryLinkCount"/>); sparse-файлы с нулевым размером на диске законны.
    /// </summary>
    public static bool NeedsAllocationProbe(uint attributes, long logical, long allocated) =>
        allocated == 0
        && logical > ResidentDataLimit
        && (attributes & FileAttributeBits.SparseFile) == 0
        && MayQueryLinkCount(attributes);

    /// <summary>Флаги модели для записи.</summary>
    public static NodeTraits TraitsFor(uint attributes, uint reparseTag, EntryDisposition disposition)
    {
        var traits = NodeTraits.None;
        if ((attributes & FileAttributeBits.Directory) != 0)
        {
            traits |= NodeTraits.Directory;
        }

        if ((attributes & FileAttributeBits.ReparsePoint) != 0)
        {
            traits |= NodeTraits.Reparse;
        }

        if (IsCloud(attributes, reparseTag))
        {
            traits |= NodeTraits.Cloud;
        }

        traits |= disposition switch
        {
            EntryDisposition.LinkNotFollowed => NodeTraits.LinkNotFollowed,
            EntryDisposition.CloudNotLoaded => NodeTraits.CloudNotLoaded,
            _ => NodeTraits.None,
        };
        return traits;
    }

    private static bool IsNameSurrogateDirectory(uint tag) => ReparseTags.IsNameSurrogate(tag);
}
