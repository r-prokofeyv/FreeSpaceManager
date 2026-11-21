using System.Text.Json;

namespace FreeSpaceManager.Core.Settings;

/// <summary>Чем закончилась загрузка настроек.</summary>
public enum SettingsLoadStatus
{
    /// <summary>Файл прочитан.</summary>
    Loaded = 0,

    /// <summary>Файла нет — умолчания.</summary>
    Missing = 1,

    /// <summary>Файл повреждён: переименован в <c>settings.json.bak</c>, загружены умолчания (FR-SET-03, показать InfoBar).</summary>
    CorruptReset = 2,

    /// <summary>Файл не прочитан из-за ошибки ввода-вывода (занят, нет доступа) — умолчания, файл не трогаем.</summary>
    ReadFailed = 3,
}

public sealed record SettingsLoadResult(AppSettings Settings, SettingsLoadStatus Status);

/// <summary>
/// Хранилище <c>settings.json</c> (ADR-012, FR-SET-03): System.Text.Json source-gen, <c>SchemaVersion</c>,
/// атомарная запись (временный файл + замена) с 3 повторами при <see cref="IOException"/>, last-writer-wins между процессами.
/// Методы синхронные: файл маленький, чтение — до создания окна, запись — при закрытии окна.
/// </summary>
public sealed class SettingsStore
{
    public const string FileName = "settings.json";
    public const string BackupFileName = "settings.json.bak";
    private const int MaxAttempts = 3;

    private readonly Action<TimeSpan> _delay;

    /// <param name="directory">Папка данных приложения (<c>%LOCALAPPDATA%\FreeSpaceManager</c>; в тестах — временная).</param>
    /// <param name="delay">Пауза между повторами (для тестов).</param>
    public SettingsStore(string directory, Action<TimeSpan>? delay = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        Directory = directory;
        _delay = delay ?? Thread.Sleep;
    }

    public string Directory { get; }

    public string FilePath => Path.Combine(Directory, FileName);

    public string BackupPath => Path.Combine(Directory, BackupFileName);

    public SettingsLoadResult Load()
    {
        string text;
        try
        {
            text = File.ReadAllText(FilePath);
        }
        catch (FileNotFoundException)
        {
            return new SettingsLoadResult(new AppSettings(), SettingsLoadStatus.Missing);
        }
        catch (DirectoryNotFoundException)
        {
            return new SettingsLoadResult(new AppSettings(), SettingsLoadStatus.Missing);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new SettingsLoadResult(new AppSettings(), SettingsLoadStatus.ReadFailed);
        }

        AppSettings? settings;
        try
        {
            settings = JsonSerializer.Deserialize(text, SettingsJsonContext.Default.AppSettings);
        }
        catch (JsonException)
        {
            settings = null;
        }

        settings = settings is null ? null : Migrate(settings);
        if (settings is null)
        {
            return new SettingsLoadResult(new AppSettings(), BackupCorrupt() ? SettingsLoadStatus.CorruptReset : SettingsLoadStatus.ReadFailed);
        }

        return new SettingsLoadResult(settings, SettingsLoadStatus.Loaded);
    }

    /// <summary>Атомарно записывает настройки. Возвращает <see langword="false"/>, если за 3 попытки записать не удалось.</summary>
    public bool Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string json = JsonSerializer.Serialize(settings with { SchemaVersion = AppSettings.CurrentSchemaVersion }, SettingsJsonContext.Default.AppSettings);
        for (int attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            string temp = Path.Combine(Directory, $"{FileName}.{Guid.NewGuid():N}.tmp");
            try
            {
                System.IO.Directory.CreateDirectory(Directory);
                File.WriteAllText(temp, json);
                File.Move(temp, FilePath, overwrite: true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TryDelete(temp);
                if (attempt < MaxAttempts)
                {
                    _delay(TimeSpan.FromMilliseconds(50 * attempt));
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Миграция по <c>SchemaVersion</c> — последовательные шаги (FR-SET-03). Версия 1 — первая, шагов пока нет.
    /// Версия ≤ 0 считается повреждением; версия новее текущей читается как есть (неизвестные поля игнорируются).
    /// </summary>
    private static AppSettings? Migrate(AppSettings settings) =>
        settings.SchemaVersion <= 0 ? null : settings;

    private bool BackupCorrupt()
    {
        try
        {
            File.Move(FilePath, BackupPath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Временный файл останется — не критично.
        }
    }
}
