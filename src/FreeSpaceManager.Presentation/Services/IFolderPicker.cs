namespace FreeSpaceManager.Presentation.Services;

/// <summary>Folder selection (<c>Microsoft.Windows.Storage.Pickers.FolderPicker</c>, FR-SCAN-02).</summary>
public interface IFolderPicker
{
    /// <returns>The path, or <see langword="null"/> if the user cancelled the selection.</returns>
    Task<string?> PickFolderAsync();
}
