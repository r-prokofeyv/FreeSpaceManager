using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Shell;

/// <summary>Правила команды «Открыть» (FR-ACT-01, ADR-018): как в Проводнике, кроме незагруженных облачных файлов.</summary>
public static class OpenPolicy
{
    /// <summary>
    /// Файл ещё не загружен из облака (<c>RECALL_ON_DATA_ACCESS</c>, <c>RECALL_ON_OPEN</c>, <c>OFFLINE</c>):
    /// открытие скачает его — перед этим предупреждение. Каталоги открываются в Проводнике без загрузки содержимого.
    /// </summary>
    public static bool RequiresCloudDownload(in NodeInfo info) =>
        !info.IsDirectory && (info.Attributes & FileAttributeBits.NeverOpenMask) != 0;
}
