using Microsoft.UI.Xaml;

namespace FreeSpaceManager.App.Views;

/// <summary>Row templates of the Details pane (UX-07). A class so that the templates can use <c>x:Bind</c>.</summary>
public sealed partial class DetailsRows : ResourceDictionary
{
    public DetailsRows()
    {
        InitializeComponent();
    }
}
