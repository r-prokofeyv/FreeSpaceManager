namespace FreeSpaceManager.Core.Shell;

/// <summary>Result for one requested object.</summary>
/// <param name="Path">The path as it was requested.</param>
/// <param name="Nested">
/// For a folder that is still on disk: paths relative to it of the objects inside that Windows did delete
/// (a folder deleted partially); empty otherwise.
/// </param>
public sealed record DeleteItemResult(string Path, DeleteOutcome Outcome, IReadOnlyList<string> Nested);
