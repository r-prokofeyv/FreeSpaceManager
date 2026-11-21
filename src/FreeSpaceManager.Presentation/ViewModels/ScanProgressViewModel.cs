using CommunityToolkit.Mvvm.ComponentModel;

using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Экран прогресса (04 §2.2, FR-SCAN-03): счётчики, объём, время, текущий каталог, «Отмена».</summary>
public sealed partial class ScanProgressViewModel : ObservableObject
{
    /// <summary>Длина текущего пути до обрезки в середине (полный путь — в подсказке).</summary>
    public const int CurrentPathMaxChars = 96;

    private readonly DisplayContext _display;

    internal ScanProgressViewModel(DisplayContext display)
    {
        _display = display;
    }

    [ObservableProperty]
    public partial string TargetPath { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string FilesText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string DirectoriesText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string SizeText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ElapsedText { get; private set; } = string.Empty;

    /// <summary>Текущий каталог, обрезанный в середине (04 §2.2).</summary>
    [ObservableProperty]
    public partial string CurrentPathText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string CurrentPathFull { get; private set; } = string.Empty;

    /// <summary>Нажата «Отмена» — ждём частичный результат.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StageText), nameof(CanCancel))]
    public partial bool IsCancelling { get; private set; }

    /// <summary>Обход завершён — подготовка результата (агрегация, сбор памяти).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StageText), nameof(CanCancel))]
    public partial bool IsFinishing { get; private set; }

    public bool CanCancel => !IsCancelling && !IsFinishing;

    public string StageText => IsCancelling
        ? _display.Strings.GetString("Progress_Cancelling")
        : IsFinishing ? _display.Strings.GetString("Progress_Finishing") : _display.Strings.GetString("Progress_Scanning");

    internal void Reset(string targetPath)
    {
        TargetPath = targetPath;
        IsCancelling = false;
        IsFinishing = false;
        Apply(new ScanProgress(0, 0, 0, 0, null, TimeSpan.Zero));
    }

    internal void Apply(ScanProgress progress)
    {
        FilesText = _display.Count(progress.Files);
        DirectoriesText = _display.Count(progress.Directories);
        SizeText = _display.Size(progress.Allocated);
        ElapsedText = DisplayFormat.Elapsed(progress.Elapsed, _display.Culture);
        if (progress.CurrentDirectory is { } current)
        {
            CurrentPathFull = current;
            CurrentPathText = DisplayFormat.MiddleEllipsis(current, CurrentPathMaxChars);
        }
    }

    internal void MarkCancelling() => IsCancelling = true;

    internal void MarkFinishing() => IsFinishing = true;
}
