using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Scanning;

/// <summary>Вид сканера (03 §5.2).</summary>
public enum ScannerKind
{
    Api = 0,
    Mft = 1,
}

/// <summary>Способ получения числа жёстких ссылок (03 §5.2, ADR-007).</summary>
public enum HardLinkMethod
{
    /// <summary><c>GetFileInformationByName</c>, если доступна, иначе по хэндлу.</summary>
    Auto = 0,

    /// <summary><c>GetFileInformationByName(FileStatByNameInfo)</c> — без хэндла.</summary>
    ByName = 1,

    /// <summary><c>CreateFileW(FILE_READ_ATTRIBUTES)</c> + <c>FileStandardInfo</c>.</summary>
    ByHandle = 2,
}

/// <summary>Тип носителя — определяет степень параллелизма (03 §5.2).</summary>
public enum StorageKind
{
    Unknown = 0,
    Ssd = 1,
    Hdd = 2,
    Network = 3,
    Removable = 4,
}

/// <summary>Что сканировать.</summary>
/// <param name="Path">Нормализованный путь в отображаемой форме (<see cref="Paths.PathInputNormalizer"/>).</param>
public sealed record ScanTarget(string Path);

/// <summary>Параметры скана.</summary>
public sealed record ScanOptions
{
    /// <summary>Учитывать жёсткие ссылки (FR-SCAN-09). По умолчанию выключено (ADR-007: накладные расходы &gt; 30%).</summary>
    public bool CountHardLinks { get; init; }

    public HardLinkMethod HardLinkMethod { get; init; }

    /// <summary>«Не раскрывать незагруженные облачные папки» (FR-SCAN-07, FR-SET-01).</summary>
    public bool DoNotExpandNotLoadedCloudFolders { get; init; }

    /// <summary>Число рабочих потоков; <see langword="null"/> — по типу носителя (03 §5.2).</summary>
    public int? Parallelism { get; init; }

    /// <summary>Сколько ошибок хранить списком (счётчик ведётся всегда).</summary>
    public int MaxStoredErrors { get; init; } = 10_000;

    /// <summary>Интервал публикации прогресса (не чаще 10 раз/с, 03 §6).</summary>
    public TimeSpan ProgressInterval { get; init; } = TimeSpan.FromMilliseconds(100);

    public SizeMode SortMode { get; init; } = SizeMode.Allocated;
}

/// <summary>Прогресс скана (FR-SCAN-03).</summary>
public sealed record ScanProgress(long Files, long Directories, long Logical, long Allocated, string? CurrentDirectory, TimeSpan Elapsed);

/// <summary>Ошибка доступа к объекту (FR-SCAN-05).</summary>
/// <param name="Path">Путь в отображаемой форме.</param>
/// <param name="Win32Error">Код ошибки Win32.</param>
public sealed record ScanError(string Path, int Win32Error);

/// <summary>Счётчики скана для диагностики и ScanBench.</summary>
/// <param name="AllocationRefined">
/// Файлы, у которых размер на диске из записи каталога (0) уточнён отдельным запросом (WOF, см. <see cref="ReparsePolicy.NeedsAllocationProbe"/>).
/// </param>
/// <param name="AllocationProbes">Отдельные запросы ради уточнения размера (сверх запросов числа ссылок).</param>
public sealed record ScanStatistics(
    long Files,
    long Directories,
    long HardLinkProbes,
    long HardLinkedFiles,
    long ReparseLinksNotFollowed,
    long CloudFiles,
    int Parallelism,
    HardLinkMethod? HardLinkMethodUsed,
    long AllocationRefined,
    long AllocationProbes,
    TimeSpan CompleteElapsed);

/// <summary>Результат скана: дерево (завершённое) и сведения об ошибках.</summary>
public sealed record ScanResult(
    FileTree Tree,
    bool Cancelled,
    bool RootAccessible,
    long ErrorCount,
    IReadOnlyList<ScanError> Errors,
    TimeSpan Elapsed,
    ScanStatistics Statistics);

/// <summary>Сканер файловой системы (03 §5.2).</summary>
public interface IScanner
{
    ScannerKind Kind { get; }

    bool CanScan(ScanTarget target);

    /// <summary>
    /// Сканирует цель. Отмена не бросает исключение: возвращается частичный результат с <see cref="ScanResult.Cancelled"/>
    /// (FR-SCAN-03), рабочие потоки завершаются в фоне.
    /// </summary>
    Task<ScanResult> ScanAsync(ScanTarget target, ScanOptions options, IProgress<ScanProgress>? progress, CancellationToken cancellationToken);
}
