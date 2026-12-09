using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

using Windows.Win32.Foundation;
using Windows.Win32.System.Com;

namespace FreeSpaceManager.Windows.Explorer;

/// <summary>Class object of <see cref="AnalyzeCommand"/>, registered by <see cref="ExplorerCommandServer"/>.</summary>
[GeneratedComClass]
internal sealed partial class AnalyzeCommandFactory(string title, Action touched) : IClassFactory
{
    private static readonly StrategyBasedComWrappers Wrappers = new();

    public unsafe HRESULT CreateInstance(object? pUnkOuter, Guid* riid, out void* ppvObject)
    {
        ppvObject = null;
        if (pUnkOuter is not null)
        {
            return HRESULT.CLASS_E_NOAGGREGATION;
        }

        touched();
        nint unknown = Wrappers.GetOrCreateComInterfaceForObject(new AnalyzeCommand(title, touched), CreateComInterfaceFlags.None);
        try
        {
            int hr = Marshal.QueryInterface(unknown, in *riid, out nint requested);
            ppvObject = (void*)requested;
            return new HRESULT(hr);
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }

    public HRESULT LockServer(BOOL fLock)
    {
        touched();
        return HRESULT.S_OK;
    }
}
