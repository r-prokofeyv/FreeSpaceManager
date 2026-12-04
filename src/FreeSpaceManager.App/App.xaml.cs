using System.ComponentModel;

using FreeSpaceManager.App.Services;
using FreeSpaceManager.App.Views;
using FreeSpaceManager.Core.Settings;
using FreeSpaceManager.Presentation;
using FreeSpaceManager.Presentation.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace FreeSpaceManager.App;

public partial class App : Application
{
    private readonly IHost _host;
    private readonly ILogger<App> _logger;
    private MainWindow? _window;
    private UiLagProbe? _lagProbe;

    public App()
    {
        InitializeComponent();

        _host = AppHost.Build(DispatcherQueue.GetForCurrentThread());
        _logger = _host.Services.GetRequiredService<ILogger<App>>();

        UnhandledException += OnXamlUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        LogMessages.AppStarting(_logger, Core.AppInfo.Version, Environment.ProcessId);
        _lagProbe = UiLagProbe.StartIfRequested(DispatcherQueue.GetForCurrentThread(), _logger);

        var viewModel = _host.Services.GetRequiredService<MainViewModel>();
        var placement = _host.Services.GetRequiredService<WindowPlacementService>();
        _window = _host.Services.GetRequiredService<MainWindow>();
        _host.Services.GetRequiredService<FolderPickerService>().Owner = _window.AppWindow.Id;
        _host.Services.GetRequiredService<FreeSpaceManager.Windows.Shell.ShellService>().OwnerWindow = WinRT.Interop.WindowNative.GetWindowHandle(_window);
        _host.Services.GetRequiredService<DialogService>().Root = _window.DialogRoot;
        _window.Closed += (_, _) =>
        {
            _lagProbe?.Stop();
            viewModel.Dispose();
            _host.Dispose();
        };

        if (placement.LoadStatus == SettingsLoadStatus.CorruptReset)
        {
            viewModel.ShowNotice(Strings.Get("Settings_CorruptReset"));
        }

        if (_lagProbe is not null)
        {
            viewModel.PropertyChanged += OnScreenChangedForProbe;
        }

        // Тома и путь из командной строки (FR-INT-01) — до первого кадра: буквы томов видны сразу (FR-SCAN-01 КП1).
        var commandLine = CommandLine.Parse(Environment.GetCommandLineArgs().Skip(1).ToArray());
        var initialization = viewModel.InitializeAsync(commandLine);

        _window.Activate();
        placement.AfterActivate();
        await initialization;
    }

    private void OnScreenChangedForProbe(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.Screen) && sender is MainViewModel vm)
        {
            _lagProbe?.BeginPhase(vm.Screen.ToString());
        }
    }

    private void OnXamlUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        LogMessages.UnhandledException(_logger, "XAML", e.Exception);
        if (_window is null)
        {
            // Окно не создано — показать диалог негде; не оставляем «невидимый» процесс.
            AppHost.Flush();
            return;
        }

        e.Handled = true;
        _window.ShowErrorDialog(e.Exception);
    }

    private void OnDomainUnhandledException(object sender, System.UnhandledExceptionEventArgs e)
    {
        LogMessages.UnhandledException(_logger, "AppDomain", e.ExceptionObject as Exception);
        AppHost.Flush();
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LogMessages.UnhandledException(_logger, "Task", e.Exception);
        e.SetObserved();
        _window?.ShowErrorDialog(e.Exception);
    }
}
