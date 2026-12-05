using System.Globalization;

using FreeSpaceManager.Core.Scanning;

namespace FreeSpaceManager.Presentation.Services;

/// <summary>Enqueues an action on the UI thread (implemented in App — <c>DispatcherQueue.TryEnqueue</c>).</summary>
public interface IUiDispatcher
{
    bool TryEnqueue(Action action);
}

/// <summary>UI strings from .resw (NFR-L10N-01). Keys use underscores (a dot in a key is an x:Uid property path).</summary>
public interface IStringProvider
{
    /// <summary>UI culture for numbers and dates (NFR-L10N-01).</summary>
    CultureInfo Culture { get; }

    string GetString(string key);

    string Format(string key, params object?[] args);
}

/// <summary>Folder selection (<c>Microsoft.Windows.Storage.Pickers.FolderPicker</c>, FR-SCAN-02).</summary>
public interface IFolderPicker
{
    /// <returns>The path, or <see langword="null"/> if the user cancelled the selection.</returns>
    Task<string?> PickFolderAsync();
}

/// <summary>
/// Full garbage collection returning memory to the OS after a scan and after the tree is discarded
/// (I1, perf.md: otherwise Private Bytes grow from scan to scan). Called in the background.
/// </summary>
public interface IMemoryCompactor
{
    void Compact();
}

/// <summary>Scan scenario events for the log (full paths — Debug only, NFR-LOG-01).</summary>
public interface IScanLog
{
    void ScanStarted(string path, bool isVolumeRoot);

    void ScanCompleted(ScanResult result);

    void ScanFailed(Exception exception);

    /// <summary>FR-SCAN-10: difference ≤ 0 — node not shown, warning in the log.</summary>
    void UnaccountedNotShown(long difference);

    /// <summary>FR-SCAN-10: volume information not obtained — node not added.</summary>
    void UnaccountedSkipped(string volumeRoot, int status);

    void CommandLineOptionIgnored(string argument);

    /// <summary>Memory diagnostics: whether the previous tree was released by the time of the collection after a new scan (I1 item 9).</summary>
    void PreviousTreeReleased(bool released);

    /// <summary>NFR-PERF-04 diagnostics: how many "Contents" rows were applied to the list and how long it took on the UI thread.</summary>
    void ContentApplied(int rows, TimeSpan elapsed);
}

/// <summary>Clipboard (FR-ACT-03). Implemented in App — <c>Windows.ApplicationModel.DataTransfer.Clipboard</c>.</summary>
public interface IClipboard
{
    /// <returns><see langword="false"/> if the clipboard is held by another program.</returns>
    bool TrySetText(string text);
}

/// <summary>Dialog button.</summary>
public enum DialogChoice
{
    /// <summary>Primary button (the action).</summary>
    Primary = 0,

    /// <summary>"Cancel" or closing the window (Esc).</summary>
    Close = 1,
}

/// <summary>Question dialog: the view model composes the texts, the adapter only shows it (<c>ContentDialog</c>).</summary>
public sealed record DialogRequest(string Title, string Content, string PrimaryText, string CloseText, DialogChoice DefaultChoice);

/// <summary>Shows question dialogs (one at a time).</summary>
public interface IDialogService
{
    Task<DialogChoice> ShowAsync(DialogRequest request);
}

/// <summary>Action on the selected objects (FR-ACT-01..04, FR-ACT-06).</summary>
public enum FileAction
{
    Open = 0,
    ShowInExplorer = 1,
    CopyPath = 2,
    Properties = 3,
    Delete = 4,
    OpenRecycleBin = 5,
}

/// <summary>Action log: kind, object count, result code; paths — Debug only (NFR-LOG-01).</summary>
public interface IActionLog
{
    void ActionCompleted(FileAction action, int objects, int win32Error, IReadOnlyList<string> paths);

    /// <summary>Deletion (FR-ACT-06): counts at Info; each path with its outcome — Debug only.</summary>
    void DeleteCompleted(Core.Shell.DeleteResult result);

    /// <summary>The scanned volume became unavailable (NFR-REL-03): status and code, no path.</summary>
    void VolumeUnavailable(Core.Volumes.VolumeStatus status, int win32Error);
}

/// <summary>Services of the "scan a target" scenario.</summary>
public sealed record ScanServices(Core.Scanning.IScanner Scanner, Core.Volumes.IVolumeService Volumes, IMemoryCompactor Compactor, IScanLog Log);

/// <summary>File action services for the results screen (I3).</summary>
public sealed record FileActionServices(Core.Shell.IShellService Shell, IClipboard Clipboard, IDialogService Dialogs, IActionLog Log);
