namespace FreeSpaceManager.Core;

/// <summary>
/// The one place that catches every exception of an operation (ARC-15). Callers are boundaries: a scan, a file action,
/// a worker or STA thread. Whatever reaches them is logged, shown or handed to a task instead of ending the process.
/// <see cref="OutOfMemoryException"/> is never caught: after it the process state cannot be trusted.
/// </summary>
public static class ErrorBoundary
{
    /// <summary>Runs <paramref name="work"/>; returns the exception it threw, or <see langword="null"/>.</summary>
    public static Exception? Run(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        try
        {
            work();
            return null;
        }
#pragma warning disable S2221 // The boundary itself: any exception type from the OS, COM or the shell must be caught here.
        catch (Exception ex) when (ex is not OutOfMemoryException)
#pragma warning restore S2221
        {
            return ex;
        }
    }

    /// <summary>Awaits <paramref name="work"/>; returns its value or the exception it threw.</summary>
    public static async Task<Attempt<T>> RunAsync<T>(Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        try
        {
            return new Attempt<T>(await work().ConfigureAwait(false), Error: null);
        }
#pragma warning disable S2221 // The boundary itself: any exception type from the OS, COM or the shell must be caught here.
        catch (Exception ex) when (ex is not OutOfMemoryException)
#pragma warning restore S2221
        {
            return new Attempt<T>(Value: default, ex);
        }
    }

    /// <summary>Awaits <paramref name="work"/>; returns the exception it threw, or <see langword="null"/>.</summary>
    public static async Task<Exception?> RunAsync(Func<Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var attempt = await RunAsync(async () =>
        {
            await work().ConfigureAwait(false);
            return true;
        }).ConfigureAwait(false); // the caller resumes on its own context
        return attempt.Error;
    }
}
