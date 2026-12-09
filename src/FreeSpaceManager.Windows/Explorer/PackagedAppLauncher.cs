using FreeSpaceManager.Core.Shell;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

namespace FreeSpaceManager.Windows.Explorer;

/// <summary>Starts the app of the package this process belongs to, with a path as the argument (FR-INT-02, ARC-13).</summary>
internal static class PackagedAppLauncher
{
    /// <summary>The <c>Application Id</c> of <c>Store/Package.appxmanifest.in</c>.</summary>
    private const string ApplicationId = "App";

    public static unsafe HRESULT Start(string path)
    {
        string? familyName = CurrentPackageFamilyName();
        if (familyName is null)
        {
            return HRESULT.E_FAIL; // not running inside a package
        }

        string appUserModelId = familyName + "!" + ApplicationId;
        string arguments = CommandLineQuoting.Quote(path);
        var manager = ApplicationActivationManager.CreateInstance<IApplicationActivationManager>();
        fixed (char* id = appUserModelId)
        fixed (char* args = arguments)
        {
            return manager.ActivateApplication(new PCWSTR(id), new PCWSTR(args), ACTIVATEOPTIONS.AO_NONE, out _);
        }
    }

    private static string? CurrentPackageFamilyName()
    {
        uint length = 0;
        if (PInvoke.GetCurrentPackageFamilyName(ref length, default) != WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER)
        {
            return null;
        }

        var buffer = new char[length];
        return PInvoke.GetCurrentPackageFamilyName(ref length, buffer) == WIN32_ERROR.ERROR_SUCCESS
            ? new string(buffer, 0, (int)length - 1)
            : null;
    }
}
