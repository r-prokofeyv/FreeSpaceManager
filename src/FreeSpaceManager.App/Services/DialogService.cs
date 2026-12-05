using FreeSpaceManager.Presentation.Services;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Services;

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
