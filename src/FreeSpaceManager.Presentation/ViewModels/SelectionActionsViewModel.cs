using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Shell;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Панель, в которой пользователь выбирает объекты.</summary>
public enum ActivePane
{
    /// <summary>Дерево папок: выделен фокус.</summary>
    Tree = 0,

    /// <summary>«Содержимое»: выбранные строки, а если их нет — фокус.</summary>
    Content = 1,
}

/// <summary>
/// Карточка «Выделено» и действия с выделенным (FR-ACT-01..04, FR-VIZ-08; UX-02, UX-09): Открыть, Показать в Проводнике,
/// Копировать путь, Свойства. Выделение — <see cref="NodeId"/>; перед действием узлы проверяются (FR-MODEL-01).
/// Пути пользователя в журнал Info не пишутся (NFR-LOG-01).
/// </summary>
public sealed partial class SelectionActionsViewModel : ObservableObject
{
    private readonly Func<FileTree> _tree;
    private readonly DisplayContext _display;
    private readonly SizeModeSelector _size;
    private readonly FileActionServices _services;

    internal SelectionActionsViewModel(Func<FileTree> tree, DisplayContext display, SizeModeSelector size, FileActionServices services)
    {
        _tree = tree;
        _display = display;
        _size = size;
        _services = services;
    }

    /// <summary>Выделенные узлы в порядке списка.</summary>
    public IReadOnlyList<NodeId> Selection { get; private set; } = [];

    /// <summary>Имя объекта или «N объектов».</summary>
    [ObservableProperty]
    public partial string Title { get; private set; } = string.Empty;

    /// <summary>Размер, число файлов, дата (один объект) или общий размер (несколько).</summary>
    [ObservableProperty]
    public partial string Details { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Glyph { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ActionErrorMessage { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsActionErrorOpen { get; set; }

    private FileTree Tree => _tree();

    /// <summary>Новое выделение (из <see cref="ResultsViewModel"/>): карточка и доступность команд.</summary>
    internal void SetSelection(IReadOnlyList<NodeId> selection)
    {
        Selection = selection;
        UpdateCard();
        OpenCommand.NotifyCanExecuteChanged();
        ShowInExplorerCommand.NotifyCanExecuteChanged();
        CopyPathCommand.NotifyCanExecuteChanged();
        PropertiesCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Открыть (Enter, двойной клик, меню; FR-ACT-01, ADR-018): как в Проводнике; облачный — с предупреждением.</summary>
    [RelayCommand(CanExecute = nameof(CanActOnOne))]
    public Task OpenAsync() => OpenNodeAsync(Selection.Count == 1 ? Selection[0] : NodeId.None);

    /// <summary>Ctrl+E (FR-ACT-02): одно окно Проводника на папку; больше 5 окон — вопрос.</summary>
    [RelayCommand(CanExecute = nameof(CanActOnAll))]
    public async Task ShowInExplorerAsync()
    {
        var paths = ActionablePaths();
        if (paths.Count == 0)
        {
            return;
        }

        var groups = ExplorerSelection.Group(paths);
        if (groups.Count > ExplorerSelection.MaxWindowsWithoutConfirmation)
        {
            var strings = _display.Strings;
            var choice = await _services.Dialogs.ShowAsync(new DialogRequest(
                strings.GetString("Explorer_ManyTitle"),
                strings.Format("Explorer_ManyContentFormat", _display.Count(groups.Count)),
                strings.GetString("Explorer_ManyOpen"),
                strings.GetString("Dialog_Cancel"),
                DialogChoice.Primary));
            if (choice != DialogChoice.Primary)
            {
                return;
            }
        }

        var outcome = ShellOutcome.Success;
        foreach (var group in groups)
        {
            var result = await RunShellAsync(() => _services.Shell.ShowInExplorerAsync(group, CancellationToken.None));
            if (result.IsError && !outcome.IsError)
            {
                outcome = result;
            }
        }

        Report(FileAction.ShowInExplorer, outcome, paths);
    }

    /// <summary>Ctrl+Shift+C (FR-ACT-03): полные пути, по строке на путь.</summary>
    [RelayCommand(CanExecute = nameof(CanActOnAll))]
    public void CopyPath()
    {
        var paths = ActionablePaths();
        if (paths.Count == 0)
        {
            return;
        }

        bool copied = _services.Clipboard.TrySetText(string.Join("\r\n", paths));
        _services.Log.ActionCompleted(FileAction.CopyPath, paths.Count, copied ? 0 : -1, paths);
        if (copied)
        {
            IsActionErrorOpen = false;
        }
        else
        {
            ShowError(_display.Strings.GetString("Action_CopyFailed"));
        }
    }

    /// <summary>Alt+Enter (FR-ACT-04): свойства одного объекта.</summary>
    [RelayCommand(CanExecute = nameof(CanActOnOne))]
    public async Task PropertiesAsync()
    {
        var paths = ActionablePaths();
        if (paths.Count != 1)
        {
            return;
        }

        var outcome = await RunShellAsync(() => _services.Shell.ShowPropertiesAsync(paths[0], CancellationToken.None));
        Report(FileAction.Properties, outcome, paths);
    }

    /// <summary>Открыть узел (Enter/двойной клик по файлу в «Содержимом»).</summary>
    internal async Task OpenNodeAsync(NodeId id)
    {
        if (!IsActionable(id))
        {
            return;
        }

        var tree = Tree;
        var info = tree.GetInfo(id);
        if (OpenPolicy.RequiresCloudDownload(info))
        {
            var strings = _display.Strings;
            var choice = await _services.Dialogs.ShowAsync(new DialogRequest(
                strings.GetString("OpenCloud_Title"),
                strings.Format("OpenCloud_ContentFormat", tree.GetName(id).ToString(), _display.Size(info.Logical)),
                strings.GetString("OpenCloud_Open"),
                strings.GetString("Dialog_Cancel"),
                DialogChoice.Close)); // по умолчанию — «Отмена» (решение владельца, ADR-018)
            if (choice != DialogChoice.Primary || !IsActionable(id))
            {
                return;
            }
        }

        string path = Tree.GetFullPath(id);
        var outcome = await RunShellAsync(() => _services.Shell.OpenAsync(path, CancellationToken.None));
        Report(FileAction.Open, outcome, [path]);
    }

    private bool CanActOnOne() => Selection.Count == 1 && IsActionable(Selection[0]);

    private bool CanActOnAll() => Selection.Count > 0 && Selection.All(IsActionable);

    /// <summary>Узел существует в модели и соответствует объекту на диске (не «неучтённое»).</summary>
    private bool IsActionable(NodeId id)
    {
        var tree = Tree;
        return tree.IsValid(id) && (tree.GetInfo(id).Flags & NodeTraits.Virtual) == 0;
    }

    private List<string> ActionablePaths()
    {
        var tree = Tree;
        return [.. Selection.Where(IsActionable).Select(tree.GetFullPath)];
    }

    private static async Task<ShellOutcome> RunShellAsync(Func<Task<ShellOutcome>> call)
    {
        try
        {
            return await call();
        }
        catch (OperationCanceledException)
        {
            return ShellOutcome.Failure(ShellOutcome.ErrorCancelled);
        }
    }

    private void Report(FileAction action, ShellOutcome outcome, List<string> paths)
    {
        _services.Log.ActionCompleted(action, paths.Count, outcome.Win32Error, paths);
        if (!outcome.IsError)
        {
            IsActionErrorOpen = false;
            return;
        }

        var strings = _display.Strings;
        string name = strings.GetString("Action_" + action);
        ShowError(strings.Format("Action_FailedFormat", name, ErrorMessages.ForWin32(outcome.Win32Error, strings)));
    }

    private void ShowError(string message)
    {
        ActionErrorMessage = message;
        IsActionErrorOpen = true;
    }

    private void UpdateCard()
    {
        var tree = Tree;
        var valid = Selection.Where(tree.IsValid).ToList();
        if (valid.Count == 0)
        {
            Title = string.Empty;
            Details = string.Empty;
            Glyph = string.Empty;
            return;
        }

        var strings = _display.Strings;
        if (valid.Count == 1)
        {
            var id = valid[0];
            var info = tree.GetInfo(id);
            Title = id == tree.Root ? tree.RootPath : NodeVisuals.Name(tree, id, info.Flags, strings);
            Glyph = NodeVisuals.Glyph(info.Flags);
            // «размер · N файлов · дата»; неизвестная дата не показывается.
            var parts = new List<string> { _display.Size(_size(info)) };
            if (info.IsDirectory)
            {
                parts.Add(strings.Format("Focus_FilesFormat", _display.Count(info.FileCount)));
            }

            string date = DisplayFormat.ShortDate(info.LastWrite, _display.Culture);
            if (date.Length > 0)
            {
                parts.Add(date);
            }

            Details = string.Join(" · ", parts);
            return;
        }

        long total = 0;
        foreach (var id in valid)
        {
            var info = tree.GetInfo(id);
            total += _size(info);
        }

        Title = strings.Format("Selection_CountFormat", _display.Count(valid.Count));
        Glyph = NodeVisuals.FileGlyph;
        Details = _display.Size(total);
    }
}
