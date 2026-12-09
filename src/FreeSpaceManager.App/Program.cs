using System.Globalization;

using FreeSpaceManager.App.Services;
using FreeSpaceManager.Presentation;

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
    [STAThread]
    private static void Main()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        IHost? host = null;
        UseOneUiLanguage();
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

    /// <summary>
    /// One language for the whole UI (ARC-14). On its own XAML (<c>x:Uid</c>) looks up only the first language of the Windows
    /// list while <c>ResourceLoader</c> matches the whole list, so with a first language the app does not have the two disagree.
    /// The override is set from that list only, never from a setting, and before XAML loads any resource.
    /// </summary>
    private static void UseOneUiLanguage()
    {
        string language = UiLanguage.Choose(GlobalizationPreferences.Languages);
        ApplicationLanguages.PrimaryLanguageOverride = language;

        // Numbers and dates follow the same language (NFR-L10N-01): both cultures, on this thread and every later one.
        var culture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
    }
}
