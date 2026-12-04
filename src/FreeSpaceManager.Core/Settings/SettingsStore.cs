using System.Text.Json;

namespace FreeSpaceManager.Core.Settings;

/// <summary>How settings loading ended.</summary>
public enum SettingsLoadStatus
{
    /// <summary>File read.</summary>
    Loaded = 0,

    /// <summary>No file — defaults.</summary>
    Missing = 1,

    /// <summary>File corrupted: renamed to <c>settings.json.bak</c>, defaults loaded (FR-SET-03, show an InfoBar).</summary>
    CorruptReset = 2,

    /// <summary>File not read due to an I/O error (locked, access denied) — defaults, the file is left untouched.</summary>
    ReadFailed = 3,
}

public sealed record SettingsLoadResult(AppSettings Settings, SettingsLoadStatus Status);

/// <summary>
/// <c>settings.json</c> store (ADR-012, FR-SET-03): System.Text.Json source-gen, <c>SchemaVersion</c>,
/// atomic write (temporary file + replace) with 3 retries on <see cref="IOException"/>, last-writer-wins across processes.
/// Methods are synchronous: the file is small, reading happens before the window is created, writing — when the window closes.
/// </summary>
public sealed class SettingsStore
{
    public const string FileName = "settings.json";
    public const string BackupFileName = "settings.json.bak";
    private const int MaxAttempts = 3;

    private readonly Action<TimeSpan> _delay;

    /// <param name="directory">Application data folder (<c>%LOCALAPPDATA%\FreeSpaceManager</c>; temporary in tests).</param>
    /// <param name="delay">Pause between retries (for tests).</param>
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

    /// <summary>Atomically writes the settings. Returns <see langword="false"/> if writing failed after 3 attempts.</summary>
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
    /// Migration by <c>SchemaVersion</c> — sequential steps (FR-SET-03). Version 1 is the first, no steps yet.
    /// Version ≤ 0 is treated as corruption; a version newer than the current one is read as is (unknown fields are ignored).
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
            // The temporary file will remain — not critical.
        }
    }
}
