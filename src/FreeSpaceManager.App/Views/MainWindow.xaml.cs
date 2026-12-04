using System.Diagnostics;

using FreeSpaceManager.App.Services;
using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Views;

internal sealed partial class MainWindow : Window
{
    private readonly ILogger<MainWindow> _logger;
    private readonly WindowPlacementService _placement;
    private bool _firstLoadedLogged;
    private bool _errorDialogOpen;

    public MainWindow(MainViewModel viewModel, WindowPlacementService placement, ILogger<MainWindow> logger)
    {
        ViewModel = viewModel;
        _placement = placement;
        _logger = logger;
        InitializeComponent();

        Title = Strings.Get("AppDisplayName");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        if (placement.Window is { } saved)
        {
            Results.TreePaneWidth = saved.TreePaneWidth;
            Results.DetailsPaneWidth = saved.DetailsPaneWidth;
        }

        placement.Restore(this, RootGrid);
        Closed += (_, _) => _placement.Save(Results.TreePaneWidth, Results.DetailsPaneWidth);
    }

    public MainViewModel ViewModel { get; }

    /// <summary>Корень XAML для окон с вопросом (<see cref="DialogService"/>).</summary>
    public XamlRoot? DialogRoot() => RootGrid.XamlRoot;

    /// <summary>Показывает диалог необработанной ошибки (03 §5.11). Безопасно вызывать с любого потока.</summary>
    public void ShowErrorDialog(Exception exception)
    {
        DispatcherQueue.TryEnqueue(async () =>
        {
            if (_errorDialogOpen || RootGrid.XamlRoot is null)
            {
                return;
            }

            _errorDialogOpen = true;
            try
            {
                var dialog = new ContentDialog
                {
                    XamlRoot = RootGrid.XamlRoot,
                    Title = Strings.Get("ErrorDialogTitle"),
                    Content = Strings.Format("ErrorDialogContentFormat", exception.Message, AppHost.LogDirectory),
                    CloseButtonText = Strings.Get("ErrorDialogClose"),
                };
                await dialog.ShowAsync();
            }
            finally
            {
                _errorDialogOpen = false;
            }
        });
    }

    private void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        if (_firstLoadedLogged)
        {
            return;
        }

        _firstLoadedLogged = true;
        using var process = Process.GetCurrentProcess();
        long elapsed = (long)(DateTime.Now - process.StartTime).TotalMilliseconds;
        LogMessages.FirstLoaded(_logger, elapsed);
        LogMessages.VolumesShown(_logger, ViewModel.Start.Volumes.Count, elapsed);
    }
}
