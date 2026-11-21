namespace FreeSpaceManager.Core.Windowing;

/// <summary>Прямоугольник в физических пикселях рабочего стола.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    public PixelRect Intersect(PixelRect other)
    {
        int x = Math.Max(X, other.X);
        int y = Math.Max(Y, other.Y);
        int r = Math.Min(Right, other.Right);
        int b = Math.Min(Bottom, other.Bottom);
        return r <= x || b <= y ? default : new PixelRect(x, y, r - x, b - y);
    }
}

/// <summary>Прямоугольник окна в DIP (эффективных пикселях).</summary>
public readonly record struct DipRect(double X, double Y, double Width, double Height)
{
    public bool IsUsable =>
        double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Width) && double.IsFinite(Height) && Width > 0 && Height > 0;
}

/// <summary>Монитор: рабочая область (без панели задач) и масштаб (1,0 = 96 DPI).</summary>
public sealed record MonitorArea(PixelRect WorkArea, double Scale, bool IsPrimary);

/// <summary>
/// Сохранение и восстановление положения окна в DIP (FR-SET-01, 04 §2).
/// Положение хранится как физические координаты, делённые на масштаб монитора окна; при восстановлении для каждого монитора
/// пробуется его масштаб и выбирается монитор, на котором окажется заголовок окна. Окно, не попадающее ни на один
/// монитор, переносится на основной (по центру рабочей области).
/// </summary>
public static class WindowPlacement
{
    /// <summary>Минимальная ширина окна, DIP (04 §2).</summary>
    public const double MinWidth = 720;

    /// <summary>Минимальная высота окна, DIP (04 §2).</summary>
    public const double MinHeight = 520;

    /// <summary>Высота полосы заголовка, по которой проверяется видимость (DIP).</summary>
    public const double TitleStrip = 32;

    /// <summary>Минимальная видимая ширина полосы заголовка (DIP), чтобы окно можно было перетащить.</summary>
    public const double MinVisibleTitleWidth = 100;

    public static DipRect ToDip(PixelRect window, double scale)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scale);
        return new DipRect(window.X / scale, window.Y / scale, window.Width / scale, window.Height / scale);
    }

    /// <summary>Физический минимальный размер окна для монитора с масштабом <paramref name="scale"/> (04 §2).</summary>
    public static (int Width, int Height) MinSize(double scale) =>
        ((int)Math.Ceiling(MinWidth * scale), (int)Math.Ceiling(MinHeight * scale));

    /// <summary>
    /// Физический прямоугольник для сохранённого DIP-прямоугольника или <see langword="null"/>, если сохранённое значение
    /// непригодно или мониторов нет (тогда — положение по умолчанию системы).
    /// </summary>
    public static PixelRect? Restore(DipRect saved, IReadOnlyList<MonitorArea> monitors)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        if (!saved.IsUsable || monitors.Count == 0)
        {
            return null;
        }

        foreach (var monitor in monitors)
        {
            var candidate = ClampSize(Scale(saved, monitor.Scale), monitor);
            if (TitleVisibleOn(candidate, monitor))
            {
                return candidate;
            }
        }

        var primary = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
        var size = ClampSize(Scale(saved, primary.Scale), primary);
        var area = primary.WorkArea;
        return new PixelRect(
            area.X + ((area.Width - size.Width) / 2),
            area.Y + ((area.Height - size.Height) / 2),
            size.Width,
            size.Height);
    }

    private static PixelRect Scale(DipRect r, double scale) =>
        new(
            (int)Math.Round(r.X * scale),
            (int)Math.Round(r.Y * scale),
            (int)Math.Round(r.Width * scale),
            (int)Math.Round(r.Height * scale));

    /// <summary>Не меньше минимума 04 §2 и не больше рабочей области монитора.</summary>
    private static PixelRect ClampSize(PixelRect r, MonitorArea monitor)
    {
        var (minW, minH) = MinSize(monitor.Scale);
        int width = Math.Min(Math.Max(r.Width, minW), Math.Max(monitor.WorkArea.Width, 1));
        int height = Math.Min(Math.Max(r.Height, minH), Math.Max(monitor.WorkArea.Height, 1));
        return r with { Width = width, Height = height };
    }

    /// <summary>Полоса заголовка видна на мониторе достаточно, чтобы окно можно было перетащить, и не уходит выше рабочей области.</summary>
    private static bool TitleVisibleOn(PixelRect window, MonitorArea monitor)
    {
        var strip = new PixelRect(window.X, window.Y, window.Width, Math.Max(1, (int)Math.Round(TitleStrip * monitor.Scale)));
        var visible = strip.Intersect(monitor.WorkArea);
        double needed = Math.Min(window.Width, MinVisibleTitleWidth * monitor.Scale);
        return visible.Width >= needed && visible.Height > 0 && window.Y >= monitor.WorkArea.Y;
    }
}
