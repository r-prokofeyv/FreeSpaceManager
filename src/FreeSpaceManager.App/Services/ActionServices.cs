using FreeSpaceManager.Presentation.Services;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Windows.ApplicationModel.DataTransfer;

namespace FreeSpaceManager.App.Services;

/// <summary>Буфер обмена (FR-ACT-03): текст сохраняется и после закрытия программы (<c>Flush</c>).</summary>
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
            return false; // буфер занят другой программой
        }
    }
}

/// <summary>Окна с вопросом (<see cref="ContentDialog"/>): тексты — из модели представления; по одному за раз.</summary>
internal sealed class DialogService : IDialogService
{
    private bool _open;

    /// <summary>Корень XAML главного окна; задаётся после его создания.</summary>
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

/// <summary>Журнал действий (NFR-LOG-01: пути — только Debug).</summary>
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
}
