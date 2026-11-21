namespace FreeSpaceManager.Presentation.Services;

/// <summary>
/// Прогресс из рабочих потоков → UI-поток: хранится только последнее значение, в очереди UI не больше одной задачи
/// (UI не захлёбывается, даже если источник сообщает чаще, чем UI успевает отрисовать).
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

    /// <summary>После <see cref="Stop"/> значения больше не применяются.</summary>
    public bool Stopped { get; private set; }

    public void Report(T value)
    {
        Volatile.Write(ref _latest, value);
        if (Interlocked.Exchange(ref _scheduled, 1) == 0 && !_dispatcher.TryEnqueue(Flush))
        {
            Volatile.Write(ref _scheduled, 0);
        }
    }

    /// <summary>Вызывается в UI-потоке.</summary>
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
