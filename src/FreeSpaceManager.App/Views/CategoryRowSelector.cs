using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Views;

/// <summary>The three kinds of rows of "Types → Categories" (UX-07).</summary>
public sealed partial class CategoryRowSelector : DataTemplateSelector
{
    public DataTemplate? Category { get; set; }

    public DataTemplate? Extension { get; set; }

    public DataTemplate? Files { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => item switch
    {
        CategoryExtensionRowViewModel => Extension,
        CategoryFilesRowViewModel => Files,
        _ => Category,
    };

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
