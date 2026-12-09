using System.Globalization;

using FreeSpaceManager.App.Services;
using FreeSpaceManager.Presentation;
using FreeSpaceManager.Windows.Explorer;

using Microsoft.Extensions.Hosting;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.Globalization;

using Windows.System.UserProfile;

namespace FreeSpaceManager.App;

/// <summary>
/// Entry point in place of the XAML-generated one (<c>DISABLE_XAML_GENERATED_MAIN</c>): the DI host lives for the whole
/// application run and is disposed when <see cref="Application.Start"/> returns, after the last window has closed (ARC-04).
/// </summary>
internal static class Program
{
    /// <summary>How long the File Explorer item's COM server (ADR-020) stays after its last use.</summary>
    private static readonly TimeSpan ExplorerServerIdle = TimeSpan.FromMinutes(1);

    [STAThread]
    private static int Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        IHost? host = null;
        UseOneUiLanguage();
        if (ExplorerCommandServer.IsRequested(args))
        {
            // The package manifest starts this exe as the COM server of the File Explorer item: no window, no host (ARC-13).
            return ExplorerCommandServer.Run(Strings.Get("ExplorerItem_Title"), ExplorerServerIdle);
        }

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

        return 0;
    }

    /// <summary>
    /// One language for the whole UI (ARC-14). On its own XAML (<c>x:Uid</c>) looks up only the first language of the Windows
    /// list while <c>ResourceLoader</c> matches the whole list, so with a first language the app does not have the two disagree.
    /// The override is set from that list, never from a setting, and before XAML loads any resource; for checks the
    /// environment variable <see cref="UiLanguage.OverrideVariable"/> may name the language instead.
    /// </summary>
    private static void UseOneUiLanguage()
    {
        string language = UiLanguage.Choose(
            GlobalizationPreferences.Languages, Environment.GetEnvironmentVariable(UiLanguage.OverrideVariable));
        ApplicationLanguages.PrimaryLanguageOverride = language;

        // Numbers and dates follow the same language (NFR-L10N-01): both cultures, on this thread and every later one.
        var culture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
    }
}
