namespace FreeSpaceManager.Presentation.Services;

/// <summary>
/// Progress from worker threads → UI thread: only the latest value is kept, at most one task in the UI queue
/// (the UI does not choke even if the source reports more often than the UI can render).
/// </summary>
internal sealed class LatestValueProgress<T> : IProgress<T>
    where T : class
{
    private readonly IUiDispatcher _dispatcher;
    private readonly Action<T> _apply;
    private T? _latest;
    private int _scheduled;

    public LatestValueProgress(IUiDispatcher dispatcher, Action<T> apply)
    {
        _dispatcher = dispatcher;
        _apply = apply;
    }

    /// <summary>After <see cref="Stop"/> values are no longer applied.</summary>
    public bool Stopped { get; private set; }

    public void Report(T value)
    {
        Volatile.Write(ref _latest, value);
        if (Interlocked.Exchange(ref _scheduled, 1) == 0 && !_dispatcher.TryEnqueue(Flush))
        {
            Volatile.Write(ref _scheduled, 0);
        }
    }

    /// <summary>Called on the UI thread.</summary>
    public void Stop() => Stopped = true;

    private void Flush()
    {
        Volatile.Write(ref _scheduled, 0);
        var value = Interlocked.Exchange(ref _latest, null);
        if (value is not null && !Stopped)
        {
            _apply(value);
        }
    }
}
