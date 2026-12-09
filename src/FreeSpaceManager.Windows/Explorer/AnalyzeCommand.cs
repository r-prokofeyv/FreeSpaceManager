using System.Runtime.InteropServices.Marshalling;

using FreeSpaceManager.Windows.Shell;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;

namespace FreeSpaceManager.Windows.Explorer;

/// <summary>
/// The "Analyze disk usage" item of File Explorer's top-level menu (FR-INT-02, ARC-13). Shown for one item; hidden for several,
/// since the app analyzes one path. The item starts the app with the path and does nothing else.
/// </summary>
[GeneratedComClass]
internal sealed partial class AnalyzeCommand(string title, Action touched) : IExplorerCommand
{
    public unsafe HRESULT GetTitle(IShellItemArray? psiItemArray, PWSTR* ppszName)
    {
        touched();
        return PInvoke.SHStrDup(title, out *ppszName);
    }

    /// <summary>The app's own icon: the first icon of the exe this server runs from (UX-11).</summary>
    public unsafe HRESULT GetIcon(IShellItemArray? psiItemArray, PWSTR* ppszIcon)
    {
        if (Environment.ProcessPath is not { Length: > 0 } exe)
        {
            *ppszIcon = default;
            return HRESULT.E_NOTIMPL;
        }

        return PInvoke.SHStrDup(exe + ",0", out *ppszIcon);
    }

    public unsafe HRESULT GetToolTip(IShellItemArray? psiItemArray, PWSTR* ppszInfotip)
    {
        *ppszInfotip = default;
        return HRESULT.E_NOTIMPL;
    }

    public unsafe HRESULT GetCanonicalName(Guid* pguidCommandName)
    {
        *pguidCommandName = ExplorerCommandServer.CommandClassId;
        return HRESULT.S_OK;
    }

    public HRESULT GetState(IShellItemArray? psiItemArray, BOOL fOkToBeSlow, out _EXPCMDSTATE pCmdState)
    {
        touched();
        pCmdState = ItemCount(psiItemArray) > 1 ? _EXPCMDSTATE.ECS_HIDDEN : _EXPCMDSTATE.ECS_ENABLED;
        return HRESULT.S_OK;
    }

    public HRESULT Invoke(IShellItemArray? psiItemArray, IBindCtx? pbc)
    {
        touched();
        if (psiItemArray is null
            || psiItemArray.GetItemAt(0, out var item).Failed
            || FileOperationRunner.PathOf(item) is not { Length: > 0 } path)
        {
            return HRESULT.E_INVALIDARG;
        }

        return PackagedAppLauncher.Start(path);
    }

    public HRESULT GetFlags(out _EXPCMDFLAGS pFlags)
    {
        pFlags = _EXPCMDFLAGS.ECF_DEFAULT;
        return HRESULT.S_OK;
    }

    public HRESULT EnumSubCommands(out IEnumExplorerCommand ppEnum)
    {
        ppEnum = null!;
        return HRESULT.E_NOTIMPL;
    }

    private static uint ItemCount(IShellItemArray? items) =>
        items is not null && items.GetCount(out uint count).Succeeded ? count : 0;
}
