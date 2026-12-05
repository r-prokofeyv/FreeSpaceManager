namespace FreeSpaceManager.Presentation.Services;

/// <summary>Shows question dialogs (one at a time).</summary>
public interface IDialogService
{
    Task<DialogChoice> ShowAsync(DialogRequest request);
}
