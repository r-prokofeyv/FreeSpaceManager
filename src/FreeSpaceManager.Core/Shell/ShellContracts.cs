namespace FreeSpaceManager.Core.Shell;

/// <summary>Итог shell-операции: успех или код ошибки Windows.</summary>
/// <param name="Win32Error">Код ошибки Windows; 0 при успехе.</param>
public readonly record struct ShellOutcome(bool Succeeded, int Win32Error)
{
    /// <summary><c>ERROR_CANCELLED</c>: пользователь отменил окно Windows (UAC, «Чем открыть») — не ошибка.</summary>
    public const int ErrorCancelled = 1223;

    public static ShellOutcome Success { get; } = new(true, 0);

    public static ShellOutcome Failure(int win32Error) => new(false, win32Error);

    /// <summary>Нужно ли показать пользователю сообщение об ошибке.</summary>
    public bool IsError => !Succeeded && Win32Error != ErrorCancelled;
}

/// <summary>
/// Shell-операции с объектами на диске (03 §5.7). Реализация — в FreeSpaceManager.Windows
/// (выделенный STA-поток, UI-поток не блокируется).
/// </summary>
public interface IShellService
{
    /// <summary>Открыть, как двойной клик в Проводнике (FR-ACT-01, ADR-018): действие по умолчанию решает Windows.</summary>
    Task<ShellOutcome> OpenAsync(string path, CancellationToken cancellationToken);

    /// <summary>Одно окно Проводника с выделенными объектами одной папки (FR-ACT-02).</summary>
    Task<ShellOutcome> ShowInExplorerAsync(ExplorerSelection selection, CancellationToken cancellationToken);

    /// <summary>Окно свойств одного объекта (FR-ACT-04).</summary>
    Task<ShellOutcome> ShowPropertiesAsync(string path, CancellationToken cancellationToken);
}
