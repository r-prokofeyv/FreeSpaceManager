using FreeSpaceManager.App.Services;
using FreeSpaceManager.App.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;

namespace FreeSpaceManager.App;

public partial class App : Application
{
    private readonly IHost _host;
    private readonly ILogger<App> _logger;
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();

        _host = AppHost.Build();
        _logger = _host.Services.GetRequiredService<ILogger<App>>();

        UnhandledException += OnXamlUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        LogMessages.AppStarting(_logger, Core.AppInfo.Version, Environment.ProcessId);
        _window = _host.Services.GetRequiredService<MainWindow>();
        _window.Closed += (_, _) => _host.Dispose();
        _window.Activate();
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
