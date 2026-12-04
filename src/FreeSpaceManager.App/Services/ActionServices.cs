using FreeSpaceManager.Core.Shell;
using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Windows.ApplicationModel.DataTransfer;

namespace FreeSpaceManager.App.Services;

/// <summary>Clipboard (FR-ACT-03): the text is kept after the program closes (<c>Flush</c>).</summary>
internal sealed class ClipboardService : IClipboard
{
    public bool TrySetText(string text)
    {
        var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
        package.SetText(text);
        try
        {
            Clipboard.SetContent(package);
            Clipboard.Flush();
            return true;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return false; // clipboard is held by another program
        }
    }
}

/// <summary>Question dialogs (<see cref="ContentDialog"/>): texts come from the view model; one at a time.</summary>
internal sealed class DialogService : IDialogService
{
    private bool _open;

    /// <summary>XAML root of the main window; set after the window is created.</summary>
    public Func<XamlRoot?> Root { get; set; } = () => null;

    public async Task<DialogChoice> ShowAsync(DialogRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var root = Root();
        if (_open || root is null)
        {
            return DialogChoice.Close;
        }

        _open = true;
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = root,
                Title = request.Title,
                Content = new TextBlock { Text = request.Content, TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = request.PrimaryText,
                CloseButtonText = request.CloseText,
                DefaultButton = request.DefaultChoice == DialogChoice.Primary ? ContentDialogButton.Primary : ContentDialogButton.Close,
            };
            return await dialog.ShowAsync() == ContentDialogResult.Primary ? DialogChoice.Primary : DialogChoice.Close;
        }
        finally
        {
            _open = false;
        }
    }
}

/// <summary>Action log (NFR-LOG-01: paths only at Debug).</summary>
internal sealed class ActionLog(ILogger<ActionLog> logger) : IActionLog
{
    public void ActionCompleted(FileAction action, int objects, int win32Error, IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        string name = action.ToString();
        LogMessages.ActionCompleted(logger, name, objects, win32Error);
        if (logger.IsEnabled(LogLevel.Debug))
        {
            foreach (string path in paths)
            {
                LogMessages.ActionPath(logger, name, path);
            }
        }
    }

    public void DeleteCompleted(DeleteResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Span<int> counts = stackalloc int[4]; // by DeleteOutcome
        foreach (var item in result.Items)
        {
            counts[(int)item.Outcome]++;
        }

        int recycled = counts[(int)DeleteOutcome.Recycled];
        int destroyed = counts[(int)DeleteOutcome.Destroyed];
        int notDeleted = counts[(int)DeleteOutcome.NotDeleted];
        int missing = counts[(int)DeleteOutcome.Missing];
        LogMessages.DeleteCompleted(logger, result.Items.Count, recycled, destroyed, notDeleted, missing, result.Unattributed);
        if (logger.IsEnabled(LogLevel.Debug))
        {
            foreach (var item in result.Items)
            {
                string outcome = item.Outcome.ToString();
                LogMessages.DeletePath(logger, outcome, item.Path, item.Nested.Count);
            }
        }
    }

    public void VolumeUnavailable(VolumeStatus status, int win32Error) =>
        LogMessages.VolumeUnavailable(logger, status.ToString(), win32Error);
}
