using CommunityToolkit.Mvvm.ComponentModel;

using FreeSpaceManager.Core.Formatting;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Progress screen (UX-04, FR-SCAN-03): counters, volume, time, current directory, "Cancel".</summary>
public sealed partial class ScanProgressViewModel : ObservableObject
{
    /// <summary>Current path length before middle truncation (full path is in the tooltip).</summary>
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

    /// <summary>Current directory, truncated in the middle (UX-04).</summary>
    [ObservableProperty]
    public partial string CurrentPathText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string CurrentPathFull { get; private set; } = string.Empty;

    /// <summary>"Cancel" pressed — waiting for the partial result.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StageText), nameof(CanCancel))]
    public partial bool IsCancelling { get; private set; }

    /// <summary>Traversal finished — preparing the result (aggregation, garbage collection).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StageText), nameof(CanCancel))]
    public partial bool IsFinishing { get; private set; }

    public bool CanCancel => !IsCancelling && !IsFinishing;

    public string StageText
    {
        get
        {
            if (IsCancelling)
            {
                return _display.Strings.GetString("Progress_Cancelling");
            }

            return IsFinishing
                ? _display.Strings.GetString("Progress_Finishing")
                : _display.Strings.GetString("Progress_Scanning");
        }
    }

    internal void Reset(string targetPath)
    {
        TargetPath = targetPath;
        IsCancelling = false;
        IsFinishing = false;
        Apply(new ScanProgress(0, 0, 0, 0, CurrentDirectory: null, TimeSpan.Zero));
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
