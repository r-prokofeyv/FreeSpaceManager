using FreeSpaceManager.App.Views;
using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Scanning;
using FreeSpaceManager.Core.Settings;
using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;
using FreeSpaceManager.Windows.Categories;
using FreeSpaceManager.Windows.Scanning;
using FreeSpaceManager.Windows.Shell;
using FreeSpaceManager.Windows.Volumes;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.UI.Dispatching;

using Serilog;
using Serilog.Events;

namespace FreeSpaceManager.App.Services;

/// <summary>DI host and logging (ARC-04, ARC-15).</summary>
internal static class AppHost
{
    private const int RetainedLogFiles = 10;
    private const long LogFileSizeLimitBytes = 5 * 1024 * 1024;
    private static readonly TimeSpan LogMaxAge = TimeSpan.FromDays(14);

    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Core.AppInfo.ProductName);

    public static string LogDirectory { get; } = Path.Combine(DataDirectory, "logs");

    /// <summary>Debug level (full paths in the log, NFR-LOG-01) via the environment variable <c>FSM_LOG_DEBUG=1</c>.</summary>
    private static bool DebugLogging => Environment.GetEnvironmentVariable("FSM_LOG_DEBUG") == "1";

    public static IHost Build(DispatcherQueue dispatcherQueue)
    {
        Directory.CreateDirectory(LogDirectory);
        DeleteOldLogs();

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Is(DebugLogging ? LogEventLevel.Debug : LogEventLevel.Information)
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(LogDirectory, "fsm-" + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-.log"),
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: LogFileSizeLimitBytes,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: RetainedLogFiles,
                formatProvider: System.Globalization.CultureInfo.InvariantCulture)
            .CreateLogger();

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory,
            DisableDefaults = true,
        });
        builder.Services.AddSerilog(dispose: true);

        builder.Services.AddSingleton<IScanner, ApiScanner>();
        builder.Services.AddSingleton<IVolumeService>(_ => new VolumeService());
        builder.Services.AddSingleton(new SettingsStore(DataDirectory));
        builder.Services.AddSingleton<WindowPlacementService>();

        builder.Services.AddSingleton<IUiDispatcher>(new DispatcherQueueUiDispatcher(dispatcherQueue));
        builder.Services.AddSingleton<IStringProvider, ResourceStringProvider>();
        builder.Services.AddSingleton<FolderPickerService>();
        builder.Services.AddSingleton<IFolderPicker>(sp => sp.GetRequiredService<FolderPickerService>());
        builder.Services.AddSingleton<IMemoryCompactor, GcMemoryCompactor>();
        builder.Services.AddSingleton<IScanLog, ScanLog>();
        builder.Services.AddSingleton<ScanServices>();

        builder.Services.AddSingleton<ShellService>();
        builder.Services.AddSingleton<DialogService>();
        builder.Services.AddSingleton(sp => new FileActionServices(
            sp.GetRequiredService<ShellService>(),
            new ClipboardService(),
            sp.GetRequiredService<DialogService>(),
            new ActionLog(sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ActionLog>>())));

        builder.Services.AddSingleton(new FileCategoryClassifier(new PerceivedTypeHint()));
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<MainWindow>();
        return builder.Build();
    }

    public static void Flush() => Log.CloseAndFlush();

    private static void DeleteOldLogs()
    {
        var threshold = DateTime.UtcNow - LogMaxAge;
        foreach (var file in Directory.EnumerateFiles(LogDirectory, "fsm-*.log"))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) < threshold)
                {
                    File.Delete(file);
                }
            }
            catch (IOException)
            {
                // The file is in use by another process; skip it.
            }
            catch (UnauthorizedAccessException)
            {
                // Access denied; skip it.
            }
        }
    }
}
