using FreeSpaceManager.App.Services;

using Microsoft.Extensions.Hosting;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace FreeSpaceManager.App;

/// <summary>
/// Entry point in place of the XAML-generated one (<c>DISABLE_XAML_GENERATED_MAIN</c>): the DI host lives for the whole
/// application run and is disposed when <see cref="Application.Start"/> returns, after the last window has closed (ARC-04).
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        IHost? host = null;
        try
        {
            Application.Start(callbackParams =>
            {
                var queue = DispatcherQueue.GetForCurrentThread();
                SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(queue));
                host?.Dispose(); // Start calls back once; the analyzer cannot know that, so ownership stays explicit
                host = AppHost.Build(queue);
                _ = new App(host.Services);
            });
        }
        finally
        {
            host?.Dispose();
        }
    }
}
