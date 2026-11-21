using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Views;

/// <summary>Стартовый экран. Логики нет: только привязки к <see cref="StartViewModel"/>.</summary>
public sealed partial class StartView : UserControl
{
    public StartView()
    {
        InitializeComponent();
    }

    /// <summary>Задаётся один раз из главного окна до загрузки.</summary>
    public StartViewModel ViewModel { get; set; } = null!;

    public MainViewModel Main { get; set; } = null!;
}
