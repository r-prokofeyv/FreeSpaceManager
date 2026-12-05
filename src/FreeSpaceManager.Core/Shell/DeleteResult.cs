namespace FreeSpaceManager.Core.Shell;

/// <summary>Result of <see cref="IShellService.DeleteAsync"/>: one entry per requested path, in request order.</summary>
/// <param name="Unattributed">
/// Windows reported deleted objects that could not be matched to a requested path (for example, a short 8.3 path):
/// the contents of folders that are still on disk are unknown.
/// </param>
public sealed record DeleteResult(IReadOnlyList<DeleteItemResult> Items, bool Unattributed = false);
