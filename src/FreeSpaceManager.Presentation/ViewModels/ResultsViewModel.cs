using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Элемент <c>BreadcrumbBar</c>: предок фокуса.</summary>
public sealed record BreadcrumbItem(NodeId Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>Ошибка доступа в списке из статус-бара (FR-SCAN-05).</summary>
public sealed record ScanErrorItem(string Path, string Message);

/// <summary>
/// Экран результата: дерево папок, «Содержимое», хлебные крошки, «Вверх», статус-бар и InfoBar ошибок (04 §2, §2.3).
/// Фокус — <see cref="NodeId"/> (FR-MODEL-01); диаграмма и её синхронизация — I3.
/// </summary>
public sealed partial class ResultsViewModel : ObservableObject
{
    private readonly DisplayContext _display;
    private FileTree _tree;
    private bool _navigating;

    internal ResultsViewModel(ScanResult result, DisplayContext display, Action<int, TimeSpan>? contentApplied = null)
    {
        _display = display;
        _tree = result.Tree;
        Cancelled = result.Cancelled;
        HasErrors = result.ErrorCount > 0;
        ErrorListTruncated = result.ErrorCount > result.Errors.Count;
        SizeModeSelector size = static (in NodeInfo info) => info.Allocated; // I2: «На диске»; переключатель — I3 (FR-SCAN-08)
        Content = new ContentListViewModel(Tree, display, size, NavigateTo, contentApplied);
        FolderTree = new FolderTreeViewModel(Tree, display, size, NavigateTo);
        ErrorItems = [.. result.Errors.Select(e => new ScanErrorItem(e.Path, ErrorMessages.ForWin32(e.Win32Error, display.Strings)))];

        var root = Tree.GetInfo(Tree.Root);
        StatusText = display.Strings.Format(
            "Status_ScanFormat",
            display.Count(root.FileCount),
            display.Size(root.Allocated),
            DisplayFormat.Elapsed(result.Elapsed, display.Culture));
        ErrorCountText = display.Count(result.ErrorCount);
        AccessErrorsMessage = display.Strings.Format("Results_AccessErrorsFormat", display.Count(result.ErrorCount));
        IsCancelledBarOpen = result.Cancelled;
        IsAccessErrorsBarOpen = result.ErrorCount > 0;
        Focus = Tree.Root;
        UpdateBreadcrumbs();
        UpdateFocusSummary();
        ContentLoad = Content.LoadAsync(Focus);
    }

    /// <summary>Пустое дерево-заглушка после <see cref="Detach"/>: модель скана отпущена.</summary>
    internal static FileTree DetachedTree { get; } = CreateDetachedTree();

    /// <summary>Дерево скана; после <see cref="Detach"/> — <see cref="DetachedTree"/>.</summary>
    public FileTree Tree => _tree;

    /// <summary>Последняя загрузка «Содержимого» (для тестов и диагностики).</summary>
    internal Task ContentLoad { get; private set; } = Task.CompletedTask;

    public string RootPath => Tree.RootPath;

    public FolderTreeViewModel FolderTree { get; }

    public ContentListViewModel Content { get; }

    public ObservableCollection<BreadcrumbItem> Breadcrumbs { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoUp))]
    public partial NodeId Focus { get; private set; }

    public bool CanGoUp => !Focus.IsNone && Focus != Tree.Root;

    /// <summary>Сводка фокуса в центральной зоне (до диаграммы I3): имя, размер, число файлов (04 §3, центр).</summary>
    [ObservableProperty]
    public partial string FocusName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string FocusSizeText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string FocusFilesText { get; private set; } = string.Empty;

    /// <summary>«Скан: N файлов · X · 0:24» (04 §2).</summary>
    public string StatusText { get; }

    public bool Cancelled { get; }

    public bool HasErrors { get; }

    public string ErrorCountText { get; }

    public IReadOnlyList<ScanErrorItem> ErrorItems { get; }

    /// <summary>Ошибок больше, чем хранится списком (<see cref="ScanOptions.MaxStoredErrors"/>).</summary>
    public bool ErrorListTruncated { get; }

    /// <summary>«Скан прерван — данные неполные» (FR-SCAN-03 КП2, 04 §2.3).</summary>
    [ObservableProperty]
    public partial bool IsCancelledBarOpen { get; set; }

    /// <summary>«N ошибок доступа — размеры могут быть занижены» (FR-SCAN-05, 04 §2.3).</summary>
    [ObservableProperty]
    public partial bool IsAccessErrorsBarOpen { get; set; }

    public string AccessErrorsMessage { get; }

    /// <summary>Переход к папке (дерево, «Содержимое», крошки). Несуществующий узел игнорируется (FR-MODEL-01).</summary>
    public void NavigateTo(NodeId id)
    {
        if (_navigating || !Tree.IsValid(id) || !Tree.GetInfo(id).IsDirectory || id == Focus)
        {
            return;
        }

        _navigating = true;
        try
        {
            Focus = id;
            FolderTree.Reveal(id);
            UpdateBreadcrumbs();
            UpdateFocusSummary();
            ContentLoad = Content.LoadAsync(id);
        }
        finally
        {
            _navigating = false;
        }
    }

    /// <summary>На уровень вверх (Backspace, Alt+↑ — 04 §6).</summary>
    public void GoUp()
    {
        if (CanGoUp)
        {
            NavigateTo(Tree.GetParent(Focus));
        }
    }

    [RelayCommand]
    public void NavigateToBreadcrumb(int index)
    {
        if (index >= 0 && index < Breadcrumbs.Count)
        {
            NavigateTo(Breadcrumbs[index].Id);
        }
    }

    /// <summary>
    /// Отбрасывание результата перед новым сканом или возвратом на старт: разрывает ссылки из объектов,
    /// которые может удерживать XAML (строки, коллекции), на модель — иначе дерево не освобождается к сбору памяти.
    /// </summary>
    internal void Detach()
    {
        FolderTree.Detach();
        Content.Detach();
        Breadcrumbs.Clear();
        _tree = DetachedTree; // само дерево освобождается, даже если кто-то ещё держит эту модель представления
    }

    private static FileTree CreateDetachedTree()
    {
        var tree = new FileTree("-");
        tree.Complete(attributeHardLinks: false);
        return tree;
    }

    private void UpdateFocusSummary()
    {
        var info = Tree.GetInfo(Focus);
        FocusName = Focus == Tree.Root ? Tree.RootPath : Tree.GetName(Focus).ToString();
        FocusSizeText = _display.Size(info.Allocated);
        FocusFilesText = _display.Strings.Format("Focus_FilesFormat", _display.Count(info.FileCount));
    }

    private void UpdateBreadcrumbs()
    {
        var chain = new List<BreadcrumbItem>();
        for (var n = Focus; !n.IsNone; n = Tree.GetParent(n))
        {
            string name = n == Tree.Root ? Tree.RootPath : Tree.GetName(n).ToString();
            chain.Add(new BreadcrumbItem(n, name));
        }

        chain.Reverse();
        Breadcrumbs.Clear();
        foreach (var item in chain)
        {
            Breadcrumbs.Add(item);
        }
    }
}
