using FreeSpaceManager.Core.Settings;
using FreeSpaceManager.Core.Windowing;
using FreeSpaceManager.Windows.Display;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

using Windows.Graphics;

namespace FreeSpaceManager.App.Services;

/// <summary>
/// Window size/position and pane widths in DIP (FR-SET-01): restored at startup with a visibility check,
/// saved on close (ADR-012). The minimum size 720×520 DIP is converted to physical pixels by the monitor DPI (UX-02).
/// </summary>
internal sealed class WindowPlacementService
{
    private readonly SettingsStore _store;
    private readonly ILogger<WindowPlacementService> _logger;
    private AppWindow? _appWindow;
    private FrameworkElement? _root;
    private PixelRect? _restoredBounds;
    private bool _maximizeOnActivate;

    public WindowPlacementService(SettingsStore store, ILogger<WindowPlacementService> logger)
    {
        _store = store;
        _logger = logger;
        var loaded = store.Load();
        Settings = loaded.Settings;
        LoadStatus = loaded.Status;
        LogMessages.SettingsLoaded(logger, loaded.Status);
    }

    public AppSettings Settings { get; private set; }

    public SettingsLoadStatus LoadStatus { get; }

    public WindowSettings? Window => Settings.Window;

    /// <summary>Before <c>Activate</c>: moves the window to the saved position (or to the primary monitor if it is not visible).</summary>
    public void Restore(Window window, FrameworkElement root)
    {
        ArgumentNullException.ThrowIfNull(window);
        _appWindow = window.AppWindow;
        _root = root;
        _appWindow.Changed += OnAppWindowChanged;
        root.Loaded += (_, _) =>
        {
            ApplyMinimumSize();
            if (root.XamlRoot is { } xamlRoot)
            {
                xamlRoot.Changed += (_, _) => ApplyMinimumSize();
            }
        };

        if (Settings.Window is { } saved
            && WindowPlacement.Restore(new DipRect(saved.X, saved.Y, saved.Width, saved.Height), MonitorService.GetMonitors()) is { } rect)
        {
            _appWindow.MoveAndResize(new RectInt32(rect.X, rect.Y, rect.Width, rect.Height));
            _restoredBounds = rect;
            _maximizeOnActivate = saved.IsMaximized;
        }
    }

    /// <summary>After <c>Activate</c>: maximize if the window was maximized.</summary>
    public void AfterActivate()
    {
        if (_maximizeOnActivate && _appWindow?.Presenter is OverlappedPresenter presenter)
        {
            presenter.Maximize();
        }
    }

    /// <summary>On window close: saves the position (in DIP by the window's monitor scale) and the pane widths.</summary>
    public void Save(double treePaneWidth, double detailsPaneWidth)
    {
        if (_appWindow is null)
        {
            return;
        }

        var presenter = _appWindow.Presenter as OverlappedPresenter;
        bool maximized = presenter?.State == OverlappedPresenterState.Maximized;
        var bounds = _restoredBounds ?? Current(_appWindow);
        double scale = _root?.XamlRoot?.RasterizationScale ?? 1;
        var dip = WindowPlacement.ToDip(bounds, scale);
        Settings = Settings with
        {
            Window = new WindowSettings
            {
                X = dip.X,
                Y = dip.Y,
                Width = dip.Width,
                Height = dip.Height,
                IsMaximized = maximized,
                TreePaneWidth = treePaneWidth,
                DetailsPaneWidth = detailsPaneWidth,
            },
        };

        if (!_store.Save(Settings))
        {
            LogMessages.SettingsSaveFailed(_logger);
        }
    }

    private static PixelRect Current(AppWindow window) =>
        new(window.Position.X, window.Position.Y, window.Size.Width, window.Size.Height);

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if ((args.DidPositionChange || args.DidSizeChange)
            && sender.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
        {
            _restoredBounds = Current(sender);
        }
    }

    private void ApplyMinimumSize()
    {
        if (_appWindow?.Presenter is OverlappedPresenter presenter && _root?.XamlRoot is { } xamlRoot)
        {
            var (width, height) = WindowPlacement.MinSize(xamlRoot.RasterizationScale);
            presenter.PreferredMinimumWidth = width;
            presenter.PreferredMinimumHeight = height;
        }
    }
}
