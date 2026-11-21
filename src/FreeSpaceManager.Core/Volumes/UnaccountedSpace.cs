using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Volumes;

/// <summary>Итог расчёта неучтённого места.</summary>
/// <param name="Difference">Занято на томе − сумма «на диске» скана; может быть ≤ 0.</param>
/// <param name="Shown">Узел добавлен (разность &gt; 0).</param>
public readonly record struct UnaccountedResult(long Difference, bool Shown)
{
    /// <summary>Разность ≤ 0 — по FR-SCAN-10 узел не показывается, в лог пишется предупреждение.</summary>
    public bool NeedsWarning => !Shown;
}

/// <summary>
/// «Системное / неучтённое» (FR-SCAN-10): (занято по <c>GetDiskFreeSpaceExW</c>) − (сумма «на диске» скана).
/// Только для скана корня тома. В режиме «Логический» узел не показывает UI (у узла логический размер 0).
/// </summary>
public static class UnaccountedSpace
{
    public static UnaccountedResult Calculate(long usedBytes, long scannedAllocated)
    {
        long difference = usedBytes - scannedAllocated;
        return new UnaccountedResult(difference, difference > 0);
    }

    /// <summary>
    /// Пересчитывает виртуальный узел дерева скана корня тома. Сумма скана берётся без прежнего виртуального узла,
    /// поэтому вызов идемпотентен (например, после повторного запроса свободного места или удаления).
    /// </summary>
    public static UnaccountedResult Apply(FileTree tree, VolumeInfo volume)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(volume);
        if (volume.Status != VolumeStatus.Ready)
        {
            throw new ArgumentException("Volume information is not available.", nameof(volume));
        }

        long scanned = tree.GetInfo(tree.Root).Allocated;
        var current = tree.UnaccountedNode;
        if (!current.IsNone)
        {
            scanned -= tree.GetInfo(current).Allocated;
        }

        var result = Calculate(volume.UsedBytes, scanned);
        tree.SetUnaccounted(result.Shown ? result.Difference : 0);
        return result;
    }

    /// <summary>Корень скана совпадает с корнем тома (сравнение без учёта регистра и завершающего «\»).</summary>
    public static bool IsVolumeRoot(string scanRoot, string volumeRoot)
    {
        ArgumentNullException.ThrowIfNull(scanRoot);
        ArgumentNullException.ThrowIfNull(volumeRoot);
        return string.Equals(scanRoot.TrimEnd('\\'), volumeRoot.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }
}
