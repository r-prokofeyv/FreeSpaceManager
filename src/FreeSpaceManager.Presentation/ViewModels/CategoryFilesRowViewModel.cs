using FreeSpaceManager.Core.Categories;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>"All files of the category", the last row of an expanded category (UX-07).</summary>
public sealed class CategoryFilesRowViewModel
{
    internal CategoryFilesRowViewModel(FileCategory category, string text)
    {
        Category = category;
        Text = text;
    }

    public FileCategory Category { get; }

    public string Text { get; }

    /// <summary>Element name for UI Automation and Narrator (NFR-A11Y-01).</summary>
    public override string ToString() => Text;
}
