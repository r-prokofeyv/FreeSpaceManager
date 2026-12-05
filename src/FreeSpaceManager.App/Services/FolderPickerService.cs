using FreeSpaceManager.Presentation.Services;

using Microsoft.UI;
using Microsoft.Windows.Storage.Pickers;

namespace FreeSpaceManager.App.Services;

/// <summary>
/// "Folder…" uses <c>Microsoft.Windows.Storage.Pickers.FolderPicker</c> (works both unpackaged and as admin, ARC-17).
/// The owner window is set after the main window is created.
/// </summary>
internal sealed class FolderPickerService : IFolderPicker
{
    public WindowId Owner { get; set; }

    public async Task<string?> PickFolderAsync()
    {
        var picker = new FolderPicker(Owner);
        var result = await picker.PickSingleFolderAsync();
        return result?.Path;
    }
}
