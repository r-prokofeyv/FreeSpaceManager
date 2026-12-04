using System.Collections.Concurrent;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace FreeSpaceManager.Windows.Shell;

/// <summary>
/// Выделенный STA-поток с очередью сообщений для shell-вызовов (03 §5.7): UI-поток не ждёт медленных путей
/// (NFR-PERF-04), окна shell (свойства) живут на потоке, который не завершается и обрабатывает сообщения;
/// на нём же в I3.2 выполняется <c>IFileOperation</c>. Задачи выполняются по одной, в порядке постановки.
/// </summary>
internal sealed unsafe class StaThread : IDisposable
{
    private const uint Infinite = 0xFFFFFFFF;
    private const uint WaitObject0 = 0;

    private readonly ConcurrentQueue<(Action Run, Action Cancel)> _queue = new();
    private readonly AutoResetEvent _signal = new(false);
    private readonly Thread _thread;
    private volatile bool _disposed;

    public StaThread(string name)
    {
        _thread = new Thread(Run) { IsBackground = true, Name = name };
        _thread.SetApartmentState(ApartmentState.STA); // CoInitializeEx(COINIT_APARTMENTTHREADED) при старте
        _thread.Start();
    }

    /// <summary>Поток, на котором выполняются задачи (для проверок).</summary>
    public int ManagedThreadId => _thread.ManagedThreadId;

    public Task<T> InvokeAsync<T>(Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Enqueue((
            () =>
            {
                try
                {
                    completion.SetResult(work());
                }
                catch (Exception ex)
                {
                    completion.SetException(ex);
                }
            },
            () => completion.TrySetCanceled()));
        _signal.Set();
        return completion.Task;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _signal.Set();
        if (Thread.CurrentThread != _thread)
        {
            _thread.Join(TimeSpan.FromSeconds(5));
        }

        _signal.Dispose();
    }

    private void Run()
    {
        var handle = (HANDLE)_signal.SafeWaitHandle.DangerousGetHandle();
        while (!_disposed)
        {
            while (!_disposed && _queue.TryDequeue(out var item))
            {
                item.Run();
            }

            uint wait = (uint)PInvoke.MsgWaitForMultipleObjectsEx(
                1, &handle, Infinite, QUEUE_STATUS_FLAGS.QS_ALLINPUT, MSG_WAIT_FOR_MULTIPLE_OBJECTS_EX_FLAGS.MWMO_INPUTAVAILABLE);
            if (wait == WaitObject0 + 1)
            {
                PumpMessages();
            }
        }

        // Оставшиеся задачи после Dispose не выполняются: вызывающие получают отмену.
        while (_queue.TryDequeue(out var item))
        {
            item.Cancel();
        }
    }

    private static void PumpMessages()
    {
        MSG msg;
        while (PInvoke.PeekMessage(&msg, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE))
        {
            PInvoke.TranslateMessage(&msg);
            PInvoke.DispatchMessage(&msg);
        }
    }
}
