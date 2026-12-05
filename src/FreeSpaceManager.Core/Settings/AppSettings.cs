namespace FreeSpaceManager.Core.Settings;

/// <summary>
/// Application settings (FR-SET-01, ADR-012). In I2 — only the window and panels; the rest is added in I6
/// (new fields with defaults need no migration; changing a field's meaning means a new <see cref="SchemaVersion"/>).
/// </summary>
public sealed record AppSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>Window size/position and panel widths; <see langword="null"/> — system defaults.</summary>
    public WindowSettings? Window { get; set; }
}
