using System.Text.Json.Serialization;

namespace FreeSpaceManager.Core.Settings;

/// <summary>
/// Настройки приложения (FR-SET-01, ADR-012). В I2 — только окно и панели; остальное добавляется в I6
/// (новые поля с умолчаниями не требуют миграции; смена смысла поля — новый <see cref="SchemaVersion"/>).
/// </summary>
public sealed record AppSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>Размер/положение окна и ширины панелей; <see langword="null"/> — умолчания системы.</summary>
    public WindowSettings? Window { get; set; }
}

/// <summary>Окно и панели в DIP (эффективных пикселях), FR-SET-01.</summary>
/// <remarks>Свойства с <c>set</c>, а не <c>init</c>: иначе source-gen System.Text.Json не применяет умолчания для отсутствующих полей.
/// Положение — физические координаты рабочего стола, делённые на масштаб монитора окна (см. <see cref="Windowing.WindowPlacement"/>).</remarks>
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
