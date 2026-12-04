namespace Spike.S1.Controls;

/// <summary>
/// Writes the spike results to the file whose path is passed in the FSM_SPIKE_REPORT environment variable
/// (temporary folder %TEMP%\FsmSpike-&lt;GUID&gt;, created by the launching script).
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
