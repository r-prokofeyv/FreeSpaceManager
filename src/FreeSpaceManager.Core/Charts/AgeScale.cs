namespace FreeSpaceManager.Core.Charts;

/// <summary>
/// Steps of the "by age" scheme (FR-VIZ-05, owner 2026-12-07): fixed edges, not relative to the folder — &lt; 1 month,
/// 1–6 months, 6–12 months, 1–2 years, 2–5 years, &gt; 5 years.
/// </summary>
public static class AgeScale
{
    /// <summary>Number of steps.</summary>
    public const int Steps = 6;

    private const long TicksPerDay = TimeSpan.TicksPerDay; // FILETIME ticks are 100 ns, as TimeSpan ticks

    /// <summary>Upper edges of steps 0–4, days.</summary>
    private static readonly int[] EdgesDays = [30, 182, 365, 730, 1826];

    /// <summary>
    /// Step of a FILETIME <paramref name="lastWrite"/> at the FILETIME <paramref name="now"/>: 0 — newest, <see cref="Steps"/> − 1 —
    /// oldest; a date in the future counts as new; -1 — no date (0 or negative).
    /// </summary>
    public static int Step(long lastWrite, long now)
    {
        if (lastWrite <= 0)
        {
            return -1;
        }

        long days = Math.Max(0, now - lastWrite) / TicksPerDay;
        int step = 0;
        while (step < EdgesDays.Length && days >= EdgesDays[step])
        {
            step++;
        }

        return step;
    }
}
