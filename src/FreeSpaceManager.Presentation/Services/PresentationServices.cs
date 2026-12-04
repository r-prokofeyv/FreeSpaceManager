using System.Globalization;

using FreeSpaceManager.Core.Scanning;

namespace FreeSpaceManager.Presentation.Services;

/// <summary>Постановка действия в очередь UI-потока (реализация в App — <c>DispatcherQueue.TryEnqueue</c>).</summary>
public interface IUiDispatcher
{
    bool TryEnqueue(Action action);
}

/// <summary>Строки UI из .resw (NFR-L10N-01). Ключи — с подчёркиванием (точка в ключе — путь свойства x:Uid).</summary>
public interface IStringProvider
{
    /// <summary>Культура UI для чисел и дат (NFR-L10N-01).</summary>
    CultureInfo Culture { get; }

    string GetString(string key);

    string Format(string key, params object?[] args);
}

/// <summary>Выбор папки (<c>Microsoft.Windows.Storage.Pickers.FolderPicker</c>, FR-SCAN-02).</summary>
public interface IFolderPicker
{
    /// <returns>Путь или <see langword="null"/>, если пользователь отменил выбор.</returns>
    Task<string?> PickFolderAsync();
}

/// <summary>
/// Полный сбор мусора с возвратом памяти ОС после скана и после отбрасывания дерева
/// (I1, perf.md: иначе Private Bytes растут от скана к скану). Вызывается в фоне.
/// </summary>
public interface IMemoryCompactor
{
    void Compact();
}

/// <summary>События сценария скана для журнала (полные пути — только Debug, NFR-LOG-01).</summary>
public interface IScanLog
{
    void ScanStarted(string path, bool isVolumeRoot);

    void ScanCompleted(ScanResult result);

    void ScanFailed(Exception exception);

    /// <summary>FR-SCAN-10: разность ≤ 0 — узел не показан, предупреждение в лог.</summary>
    void UnaccountedNotShown(long difference);

    /// <summary>FR-SCAN-10: сведения о томе не получены — узел не добавлен.</summary>
    void UnaccountedSkipped(string volumeRoot, int status);

    void CommandLineOptionIgnored(string argument);

    /// <summary>Диагностика памяти: освобождено ли предыдущее дерево к моменту сбора после нового скана (I1 п. 9).</summary>
    void PreviousTreeReleased(bool released);

    /// <summary>Диагностика NFR-PERF-04: сколько строк «Содержимого» применено к списку и сколько это заняло в UI-потоке.</summary>
    void ContentApplied(int rows, TimeSpan elapsed);
}

/// <summary>Буфер обмена (FR-ACT-03). Реализация в App — <c>Windows.ApplicationModel.DataTransfer.Clipboard</c>.</summary>
public interface IClipboard
{
    /// <returns><see langword="false"/>, если буфер занят другой программой.</returns>
    bool TrySetText(string text);
}

/// <summary>Кнопка диалога.</summary>
public enum DialogChoice
{
    /// <summary>Основная кнопка (действие).</summary>
    Primary = 0,

    /// <summary>«Отмена» или закрытие окна (Esc).</summary>
    Close = 1,
}

/// <summary>Окно с вопросом: тексты собирает модель представления, адаптер только показывает (<c>ContentDialog</c>).</summary>
public sealed record DialogRequest(string Title, string Content, string PrimaryText, string CloseText, DialogChoice DefaultChoice);

/// <summary>Показ окна с вопросом (по одному за раз).</summary>
public interface IDialogService
{
    Task<DialogChoice> ShowAsync(DialogRequest request);
}

/// <summary>Действие с выделенными объектами (FR-ACT-01..04).</summary>
public enum FileAction
{
    Open = 0,
    ShowInExplorer = 1,
    CopyPath = 2,
    Properties = 3,
}

/// <summary>Журнал действий: вид, число объектов, код результата; пути — только Debug (NFR-LOG-01).</summary>
public interface IActionLog
{
    void ActionCompleted(FileAction action, int objects, int win32Error, IReadOnlyList<string> paths);
}

/// <summary>Сервисы действий с файлами для экрана результата (I3).</summary>
public sealed record FileActionServices(Core.Shell.IShellService Shell, IClipboard Clipboard, IDialogService Dialogs, IActionLog Log);
