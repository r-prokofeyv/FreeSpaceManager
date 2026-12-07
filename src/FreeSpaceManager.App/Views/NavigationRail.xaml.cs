using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Views;

/// <summary>Left rail (UX-02): an own control, two buttons today. No logic: only bindings to <see cref="MainViewModel"/>.</summary>
public sealed partial class NavigationRail : UserControl
{
    public NavigationRail()
    {
        InitializeComponent();
    }

    /// <summary>Set once from the main window before loading.</summary>
    public MainViewModel Main { get; set; } = null!;
}
