using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Views;

/// <summary>Экран прогресса. Логики нет: только привязки к <see cref="ScanProgressViewModel"/>.</summary>
public sealed partial class ScanProgressView : UserControl
{
    public ScanProgressView()
    {
        InitializeComponent();
    }

    /// <summary>Задаётся один раз из главного окна до загрузки.</summary>
    public ScanProgressViewModel ViewModel { get; set; } = null!;

    public MainViewModel Main { get; set; } = null!;
}
