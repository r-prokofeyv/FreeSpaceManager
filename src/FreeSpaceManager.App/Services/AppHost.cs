using FreeSpaceManager.App.ViewModels;
using FreeSpaceManager.App.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;

namespace FreeSpaceManager.App.Services;

/// <summary>DI-хост и логирование (03 §4, §5.11).</summary>
internal static class AppHost
{
    private const int RetainedLogFiles = 10;
    private const long LogFileSizeLimitBytes = 5 * 1024 * 1024;
    private static readonly TimeSpan LogMaxAge = TimeSpan.FromDays(14);

    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Core.AppInfo.ProductName);

    public static string LogDirectory { get; } = Path.Combine(DataDirectory, "logs");

    public static IHost Build()
    {
        Directory.CreateDirectory(LogDirectory);
        DeleteOldLogs();

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(LogDirectory, $"fsm-{Environment.ProcessId}-.log"),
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
                // Файл занят другим процессом — пропускаем.
            }
            catch (UnauthorizedAccessException)
            {
                // Нет доступа — пропускаем.
            }
        }
    }
}
