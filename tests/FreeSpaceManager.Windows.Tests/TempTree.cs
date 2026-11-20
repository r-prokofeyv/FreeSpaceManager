using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace FreeSpaceManager.Windows.Tests;

/// <summary>
/// Временное дерево <c>%TEMP%\FsmTest-&lt;GUID&gt;</c> (AGENTS.md: изменения — только во временных папках теста).
/// Удаляется в <see cref="Dispose"/>; перед удалением снимаются запреты ACL, выставленные тестом.
/// Файлы создаются только записью; на чтение данных файлы не открываются.
/// </summary>
internal sealed class TempTree : IDisposable
{
    private readonly List<string> _deniedDirectories = [];

    public TempTree()
    {
        Root = Path.Combine(Path.GetTempPath(), "FsmTest-" + Guid.NewGuid().ToString("D"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    /// <summary>Каталоги, доступ к которым вернуть не удалось (сообщить владельцу).</summary>
    public static IReadOnlyList<string> LeftBehind => s_leftBehind;

    private static readonly List<string> s_leftBehind = [];

    public string Dir(string relative)
    {
        string path = Path.Combine(Root, relative);
        Directory.CreateDirectory(path);
        return path;
    }

    public string File(string relative, int bytes, byte fill = (byte)'x')
    {
        string path = Path.Combine(Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var data = new byte[bytes];
        Array.Fill(data, fill);
        System.IO.File.WriteAllBytes(path, data);
        return path;
    }

    public string TextFile(string relative, int approxBytes)
    {
        var sb = new StringBuilder(approxBytes + 64);
        int line = 0;
        while (sb.Length < approxBytes)
        {
            sb.Append("FreeSpaceManager compressible line ").Append(line++ % 100).Append('\n');
        }

        string path = Path.Combine(Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, sb.ToString());
        return path;
    }

    /// <summary>Junction через <c>mklink /J</c> (права администратора не нужны).</summary>
    public string Junction(string relative, string target)
    {
        string path = Path.Combine(Root, relative);
        Run("cmd.exe", $"/c mklink /J \"{path}\" \"{target}\"");
        return path;
    }

    /// <summary>Жёсткая ссылка через <c>mklink /H</c>.</summary>
    public string HardLink(string relative, string existing)
    {
        string path = Path.Combine(Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Run("cmd.exe", $"/c mklink /H \"{path}\" \"{existing}\"");
        return path;
    }

    /// <summary>Запрет «чтение содержимого папки» для текущего пользователя (FR-SCAN-05).</summary>
    public void DenyList(string directory)
    {
        var info = new DirectoryInfo(directory);
        var security = info.GetAccessControl();
        security.AddAccessRule(DenyRule());
        info.SetAccessControl(security);
        _deniedDirectories.Add(directory);
    }

    public static string Run(string file, string arguments)
    {
        var psi = new ProcessStartInfo(file, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var process = Process.Start(psi)!;
        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{file} {arguments} → {process.ExitCode}: {output}");
        }

        return output;
    }

    public void Dispose()
    {
        bool restored = true;
        foreach (string directory in _deniedDirectories)
        {
            try
            {
                var info = new DirectoryInfo(directory);
                var security = info.GetAccessControl();
                security.RemoveAccessRule(DenyRule());
                info.SetAccessControl(security);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or InvalidOperationException)
            {
                restored = false;
                lock (s_leftBehind)
                {
                    s_leftBehind.Add(directory);
                }

                Console.Error.WriteLine($"FSM: could not restore access to {directory}: {ex.Message}. Not forcing deletion.");
            }
        }

        if (!restored)
        {
            return;
        }

        // Антивирус/индексатор может ненадолго держать только что записанные файлы («delete pending») → повторы.
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(Root))
                {
                    Directory.Delete(Root, recursive: true);
                }

                return;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                if (attempt < 20)
                {
                    Thread.Sleep(100);
                    continue;
                }

                lock (s_leftBehind)
                {
                    s_leftBehind.Add(Root);
                }

                Console.Error.WriteLine($"FSM: could not delete {Root}: {ex.Message}");
                return;
            }
        }
    }

    private static FileSystemAccessRule DenyRule() =>
        new(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Deny);
}
