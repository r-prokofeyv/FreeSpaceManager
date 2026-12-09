using Windows.Win32;
using Windows.Win32.System.Com;

namespace FreeSpaceManager.Windows.Explorer;

/// <summary>
/// The out-of-process COM server behind the item in File Explorer's menu (ADR-020, ARC-13): the package manifest declares this
/// exe with <see cref="Switch"/> as the server of <see cref="CommandClassId"/>. COM starts it when File Explorer needs the item;
/// it leaves when nobody has used it for <c>idleTimeout</c>, so no managed code ever runs inside File Explorer itself.
/// </summary>
public static class ExplorerCommandServer
{
    /// <summary>The argument the manifest passes to the exe to start the server instead of the window.</summary>
    public const string Switch = "-ExplorerCommandServer";

    /// <summary>Class id of the command, the same as in <c>Store/Package.appxmanifest.in</c>.</summary>
    public static readonly Guid CommandClassId = new(0x7b6f2d5a, 0x3c84, 0x4e1b, 0x9a, 0x0d, 0x5e, 0x2f, 0x81, 0xc4, 0xd7, 0xa3); // 7b6f2d5a-3c84-4e1b-9a0d-5e2f81c4d7a3

    public static bool IsRequested(IEnumerable<string> arguments) =>
        arguments.Any(a => string.Equals(a, Switch, StringComparison.OrdinalIgnoreCase));

    /// <summary>Runs the server until it has been idle for <paramref name="idleTimeout"/>; returns the process exit code.</summary>
    /// <param name="title">The item's text, in the UI language.</param>
    public static int Run(string title, TimeSpan idleTimeout)
    {
        ArgumentException.ThrowIfNullOrEmpty(title);
        int exitCode = 1;
        var thread = new Thread(() => exitCode = RunOnThread(title, idleTimeout)) { IsBackground = false };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        thread.Join();
        return exitCode;
    }

    private static unsafe int RunOnThread(string title, TimeSpan idleTimeout)
    {
        if (PInvoke.CoInitializeEx(pvReserved: null, COINIT.COINIT_MULTITHREADED).Failed)
        {
            return 1;
        }

        try
        {
            long lastUse = Environment.TickCount64;
            void Touched() => Interlocked.Exchange(ref lastUse, Environment.TickCount64);

            var factory = new AnalyzeCommandFactory(title, Touched);
            uint cookie;
            var classId = CommandClassId;
            if (PInvoke.CoRegisterClassObject(&classId, factory, CLSCTX.CLSCTX_LOCAL_SERVER, REGCLS.REGCLS_MULTIPLEUSE, &cookie).Failed)
            {
                return 2;
            }

            try
            {
                while (Environment.TickCount64 - Interlocked.Read(ref lastUse) < idleTimeout.TotalMilliseconds)
                {
                    Thread.Sleep(500);
                }
            }
            finally
            {
                _ = PInvoke.CoRevokeClassObject(cookie);
            }

            return 0;
        }
        finally
        {
            PInvoke.CoUninitialize();
        }
    }
}
