namespace FreeSpaceManager.Core.Categories;

/// <summary>Step 3 of the classification (FR-LIST-03): the Windows hint for an extension (<c>AssocGetPerceivedType</c>, ARC-10).</summary>
public interface IFileTypeHint
{
    /// <summary>Category for <paramref name="extension"/> (any case, no dot) or <see langword="null"/> — no hint.</summary>
    FileCategory? GetCategory(string extension);
}
