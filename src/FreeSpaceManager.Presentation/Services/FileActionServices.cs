namespace FreeSpaceManager.Presentation.Services;

/// <summary>File action services for the results screen (I3).</summary>
public sealed record FileActionServices(Core.Shell.IShellService Shell, IClipboard Clipboard, IDialogService Dialogs, IActionLog Log);
