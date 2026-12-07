using System.ComponentModel;
using System.Diagnostics;

using FreeSpaceManager.App.Services;
using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FreeSpaceManager.App.Views;

internal sealed partial class MainWindow : Window
{
    private const double MinDragWidth = 48; // as TitleBarMinDragRegionWidth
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

        Title = viewModel.WindowTitle;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall; // caption buttons as high as the 48 px bar
        Commands.Loaded += (_, _) => FitCommands();
        Commands.ToggleTreeRequested += (_, _) => Commands.ShowTreeState(Results.ToggleTreePane());
        viewModel.PropertyChanged += OnViewModelPropertyChanged;

        if (placement.Window is { } saved)
        {
            Results.TreePaneWidth = saved.TreePaneWidth;
            Results.DetailsPaneWidth = saved.DetailsPaneWidth;
        }

        placement.Restore(this, RootGrid);
        Closed += (_, _) => _placement.Save(Results.TreePaneWidth, Results.DetailsPaneWidth);

        // NFR-REL-03, ARC-07: the scanned volume is polled only while the window is active.
        Activated += (_, e) => ViewModel.SetWindowActive(e.WindowActivationState != WindowActivationState.Deactivated);
    }

    public MainViewModel ViewModel { get; }

    /// <summary>XAML root for question dialogs (<see cref="DialogService"/>).</summary>
    public XamlRoot? DialogRoot() => RootGrid.XamlRoot;

    /// <summary>Shows the unhandled error dialog (ARC-15). Safe to call from any thread.</summary>
    public void ShowErrorDialog(Exception exception) =>
        DispatcherQueue.TryEnqueue(() => _ = ShowErrorDialogCoreAsync(exception));

    private async Task ShowErrorDialogCoreAsync(Exception exception)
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
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            // Another ContentDialog is open (only one at a time in WinUI): the error is already logged, do not loop
            // back into the unhandled-exception handler (ARC-15).
            LogMessages.ErrorDialogNotShown(_logger, ex);
        }
        finally
        {
            _errorDialogOpen = false;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(MainViewModel.WindowTitle), StringComparison.Ordinal))
        {
            Title = ViewModel.WindowTitle; // the taskbar and Alt+Tab name the window as the bar does
        }
    }

    private void OnTitleBarSizeChanged(object sender, SizeChangedEventArgs e) => FitCommands();

    /// <summary>Room for the title bar content: the bar without the icon, the drag area and the caption buttons (UX-02).</summary>
    private void FitCommands()
    {
        if (RootGrid.XamlRoot is not { } root || !Commands.IsLoaded)
        {
            return;
        }

        double left = Commands.TransformToVisual(AppTitleBar).TransformPoint(default).X;
        double captions = AppWindow.TitleBar.RightInset / root.RasterizationScale;
        Commands.Fit(AppTitleBar.ActualWidth - left - captions - MinDragWidth);
    }

    private void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        if (_firstLoadedLogged)
        {
            return;
        }

        _firstLoadedLogged = true;
        using var process = Process.GetCurrentProcess();
        // From process start, so a Stopwatch cannot be used (NFR-PERF-03); UTC: a daylight saving switch does not skew it.
        long elapsed = (long)(DateTime.UtcNow - process.StartTime.ToUniversalTime()).TotalMilliseconds;
        LogMessages.FirstLoaded(_logger, elapsed);
        LogMessages.VolumesShown(_logger, ViewModel.Start.Volumes.Count, elapsed);
    }
}
