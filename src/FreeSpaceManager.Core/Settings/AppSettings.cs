using System.Text.Json.Serialization;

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

/// <summary>Window and panels in DIP (effective pixels), FR-SET-01.</summary>
/// <remarks>Properties with <c>set</c>, not <c>init</c>: otherwise System.Text.Json source-gen does not apply defaults for missing fields.
/// The position is physical desktop coordinates divided by the scale of the window's monitor (see <see cref="Windowing.WindowPlacement"/>).</remarks>
public sealed record WindowSettings
{
    public const double DefaultTreePaneWidth = 280;
    public const double DefaultDetailsPaneWidth = 360;

    public double X { get; set; }

    public double Y { get; set; }

    public double Width { get; set; }

    public double Height { get; set; }

    public bool IsMaximized { get; set; }

    public double TreePaneWidth { get; set; } = DefaultTreePaneWidth;

    public double DetailsPaneWidth { get; set; } = DefaultDetailsPaneWidth;
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
