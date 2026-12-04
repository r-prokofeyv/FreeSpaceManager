using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Views;

/// <summary>Start screen. No logic: only bindings to <see cref="StartViewModel"/>.</summary>
public sealed partial class StartView : UserControl
{
    public StartView()
    {
        InitializeComponent();
    }

    /// <summary>Set once from the main window before loading.</summary>
    public StartViewModel ViewModel { get; set; } = null!;

    public MainViewModel Main { get; set; } = null!;
}
