using FreeSpaceManager.Core.Settings;
using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Views;

/// <summary>
/// Экран результата. Code-behind — только визуальная логика раскладки (ширины и сворачивание панелей);
/// поведение — в <see cref="ResultsViewModel"/>.
/// </summary>
public sealed partial class ResultsView : UserControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(ResultsViewModel), typeof(ResultsView), new PropertyMetadata(null, OnViewModelChanged));

    private double _treeWidthBeforeCollapse = WindowSettings.DefaultTreePaneWidth;

    public ResultsView()
    {
        InitializeComponent();
    }

    /// <summary>Новый результат после каждого скана (<see langword="null"/> вне экрана результата).</summary>
    public ResultsViewModel? ViewModel
    {
        get => (ResultsViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public MainViewModel Main { get; set; } = null!;

    /// <summary>Ширина дерева в DIP (FR-SET-01); 0 — панель свёрнута, сохраняется ширина до сворачивания.</summary>
    public double TreePaneWidth
    {
        get => TreeColumn.ActualWidth > 0 ? TreeColumn.ActualWidth : _treeWidthBeforeCollapse;
        set => TreeColumn.Width = new GridLength(Math.Max(120, value));
    }

    /// <summary>Ширина панели деталей в DIP (FR-SET-01).</summary>
    public double DetailsPaneWidth
    {
        get => DetailsColumn.ActualWidth > 0 ? DetailsColumn.ActualWidth : DetailsColumn.Width.Value;
        set => DetailsColumn.Width = new GridLength(Math.Max(DetailsColumn.MinWidth, value));
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ResultsView view && e.NewValue is not null)
        {
            view.Bindings.Update();
        }
    }

    /// <summary>Сворачиваемая панель дерева (04 §2).</summary>
    private void OnToggleTreePane(object sender, RoutedEventArgs e)
    {
        if (TreeColumn.Width.Value > 0)
        {
            _treeWidthBeforeCollapse = TreeColumn.ActualWidth;
            TreeColumn.Width = new GridLength(0);
            TreeList.Visibility = Visibility.Collapsed;
            TreeSplitter.Visibility = Visibility.Collapsed;
        }
        else
        {
            TreeColumn.Width = new GridLength(_treeWidthBeforeCollapse);
            TreeList.Visibility = Visibility.Visible;
            TreeSplitter.Visibility = Visibility.Visible;
        }
    }
}
