namespace FreeSpaceManager.Core.Categories;

/// <summary>File category (FR-LIST-03). Names match the <c>id</c> values in <c>categories.json</c> (ARC-10).</summary>
public enum FileCategory
{
    Video = 0,
    Audio = 1,
    Images = 2,
    Documents = 3,
    Archives = 4,
    Programs = 5,
    System = 6,
    Other = 7,
}

/// <summary>Step 3 of the classification (FR-LIST-03): the Windows hint for an extension (<c>AssocGetPerceivedType</c>, ARC-10).</summary>
public interface IFileTypeHint
{
    /// <summary>Category for <paramref name="extension"/> (lower case, no dot) or <see langword="null"/> — no hint.</summary>
    FileCategory? GetCategory(string extension);
}
