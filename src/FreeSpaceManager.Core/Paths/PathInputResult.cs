namespace FreeSpaceManager.Core.Paths;

/// <summary>Path normalization result.</summary>
/// <param name="Path">Path in display form (without <c>\\?\</c>), or <see langword="null"/> on error.</param>
/// <param name="Error">Rejection reason.</param>
/// <param name="IsUnc">The path is UNC (<c>\\server\share…</c>).</param>
public readonly record struct PathInputResult(string? Path, PathInputError Error, bool IsUnc)
{
    public bool IsValid => Error == PathInputError.None;
}
