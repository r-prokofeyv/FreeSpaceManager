using System.Diagnostics;

namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// A <c>subst</c> drive letter over the test's own folder: removing the letter makes the volume vanish for the app, as an
/// ejected drive does; defining it again brings the volume back. The mapping lives only in the current logon session and is
/// removed in <see cref="Dispose"/>; nothing on disk is touched.
/// </summary>
internal sealed class SubstDrive : IDisposable
{
    private readonly string _target;

    private SubstDrive(string root, string target)
    {
        Root = root;
        _target = target;
    }

    /// <summary>The letter with a colon, e.g. <c>R:</c>.</summary>
    public string Root { get; }

    /// <summary>Maps the first free letter from Z: down to <paramref name="target"/>.</summary>
    public static SubstDrive Create(string target)
    {
        var used = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        char letter = Enumerable.Range('M', 'Z' - 'M' + 1).Select(c => (char)c).Reverse().FirstOrDefault(c => !used.Contains(c));
        if (letter == default)
        {
            Assert.Inconclusive("No free drive letter for subst.");
        }

        var drive = new SubstDrive(letter + ":", target);
        Assert.IsTrue(drive.Define(), "subst failed for " + drive.Root);
        return drive;
    }

    /// <summary>Defines the letter; returns when the volume is visible.</summary>
    public bool Define() => Run(Root + " \"" + _target + "\"") && Wait(exists: true);

    /// <summary>Removes the letter; returns when the volume is gone.</summary>
    public bool Remove() => Run(Root + " /d") && Wait(exists: false);

    public void Dispose()
    {
        if (Directory.Exists(Root + @"\"))
        {
            Remove();
        }
    }

    private bool Wait(bool exists)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(10))
        {
            if (Directory.Exists(Root + @"\") == exists)
            {
                return true;
            }

            Thread.Sleep(50);
        }

        return false;
    }

    private static bool Run(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("subst.exe", arguments) { UseShellExecute = false, CreateNoWindow = true })!;
        process.WaitForExit();
        return process.ExitCode == 0;
    }
}
