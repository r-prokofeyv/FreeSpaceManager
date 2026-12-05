using System.Collections.Concurrent;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace FreeSpaceManager.Windows.Shell;

/// <summary>
/// Dedicated STA thread with a message queue for shell calls (ARC-11): the UI thread does not wait for slow paths
/// (NFR-PERF-04); shell windows (properties) live on a thread that does not exit and pumps messages;
/// in I3.2 <c>IFileOperation</c> also runs on it. Tasks run one at a time, in the order they were queued.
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
        _thread.SetApartmentState(ApartmentState.STA); // CoInitializeEx(COINIT_APARTMENTTHREADED) at start
        _thread.Start();
    }

    /// <summary>Thread on which tasks run (for checks).</summary>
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
#pragma warning disable CA1031 // Every exception goes to the caller's task: one escaping this thread would end the process and leave the task pending.
                catch (Exception ex)
#pragma warning restore CA1031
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
#pragma warning disable S3869 // MsgWaitForMultipleObjectsEx takes an array of raw handles; the event outlives the loop.
        var handle = (HANDLE)_signal.SafeWaitHandle.DangerousGetHandle();
#pragma warning restore S3869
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

        // Tasks remaining after Dispose are not run: callers get cancellation.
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
