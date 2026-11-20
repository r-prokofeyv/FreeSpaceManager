namespace Spike.S1.Controls;

/// <summary>
/// Пишет результаты спайка в файл, путь которого передан в переменной окружения FSM_SPIKE_REPORT
/// (временная папка %TEMP%\FsmSpike-&lt;GUID&gt;, создаётся запускающим скриптом).
/// </summary>
internal static class SpikeReport
{
    private static readonly Lock Gate = new();

    public static void Write(string line)
    {
        var path = Environment.GetEnvironmentVariable("FSM_SPIKE_REPORT");
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        lock (Gate)
        {
            File.AppendAllText(path, line + Environment.NewLine);
        }
    }
}
