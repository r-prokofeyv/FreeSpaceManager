using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Views;

/// <summary>Progress screen. No logic: only bindings to <see cref="ScanProgressViewModel"/>.</summary>
public sealed partial class ScanProgressView : UserControl
{
    public ScanProgressView()
    {
        InitializeComponent();
    }

    /// <summary>Set once from the main window before loading.</summary>
    public ScanProgressViewModel ViewModel { get; set; } = null!;

    public MainViewModel Main { get; set; } = null!;
}
