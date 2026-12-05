// Spike S2, mode --explorer (I3.2, step 1): does Windows really handle deletion "as in File Explorer"?
// Works ONLY inside %TEMP%\FsmSpike-<GUID>, created by this process. Only our own FsmSpike-<GUID>-* files may reach
// the Recycle Bin; the Recycle Bin is not emptied, nothing is restored or deleted from it.
// Windows dialogs are answered automatically via UI Automation (the answer of each scenario is fixed below).
// Outcome: docs/decisions.md (ADR-017).
using System.Text;
using System.Windows.Automation;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

namespace Spike.S2.Delete;

internal static class ExplorerMode
{
    private const FILEOPERATION_FLAGS AsExplorer = FILEOPERATION_FLAGS.FOFX_RECYCLEONDELETE | FILEOPERATION_FLAGS.FOF_WANTNUKEWARNING;

    private static readonly string[] No = ["No", "Нет"];
    private static readonly string[] Skip = ["Skip", "Пропустить"];
    private static readonly string[] Cancel = ["Cancel tile", "Отменить", "Отмена"];

    public static int Run(string[] only)
    {
        var guid = Guid.NewGuid();
        var root = Path.Combine(Path.GetTempPath(), $"FsmSpike-{guid}");
        Directory.CreateDirectory(root);
        var report = new StringBuilder();
        void Log(string line)
        {
            Console.WriteLine(line);
            report.AppendLine(line);
        }

        var recycled = new List<string>();
        string NewFile(string name, int bytes = 64)
        {
            var p = Path.Combine(root, $"FsmSpike-{guid}-{name}");
            File.WriteAllBytes(p, new byte[bytes]);
            return p;
        }

        bool Wanted(string id) => only.Length == 0 || only.Contains(id, StringComparer.OrdinalIgnoreCase);
        var uncRoot = @"\\localhost\" + root[0] + "$" + root[2..];

        void Scenario(string title, FILEOPERATION_FLAGS flags, string[] paths, string[]? answer, string? marker = null)
        {
            Log("");
            Log($"== {title} ==");
            Log($"  flags = {flags}; auto-answer = {(answer is null ? "none" : string.Join("/", answer))}");
            foreach (var p in paths)
            {
                if (!Path.GetFullPath(p).StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    && !p.StartsWith(uncRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Refusing to touch path outside spike root: {p}");
                }
            }

            using var responder = new DialogResponder(answer, marker);
            var result = ShellDelete.Run(paths, flags, veto: null);
            responder.Stop();
            int moved = 0, destroyed = 0, failed = 0;
            var codes = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var line in result.Log)
            {
                if (line.StartsWith("PostDeleteItem", StringComparison.Ordinal))
                {
                    if (paths.Length > 5)
                    {
                        codes[line[(line.IndexOf("hrDelete=", StringComparison.Ordinal) + 9)..][..10]] = codes.GetValueOrDefault(line[(line.IndexOf("hrDelete=", StringComparison.Ordinal) + 9)..][..10]) + 1;
                    }

                    moved += line.EndsWith("MOVED to Recycle Bin", StringComparison.Ordinal) ? 1 : 0;
                    destroyed += line.Contains("DESTROYED", StringComparison.Ordinal) ? 1 : 0;
                    failed += line.Contains("=> FAILED", StringComparison.Ordinal) ? 1 : 0;
                }

                if (paths.Length <= 5 || !line.StartsWith('P'))
                {
                    Log("  " + Shorten(line.Replace(root, "<root>", StringComparison.OrdinalIgnoreCase)));
                }
            }

            foreach (var d in responder.Seen)
            {
                Log("  dialog: " + d);
            }

            if (codes.Count > 0)
            {
                Log($"  hrDelete histogram: {string.Join(", ", codes.Select(c => $"{c.Key}×{c.Value}"))}");
            }

            Log($"  PerformOperations = 0x{result.PerformHr.Value:X8}, AnyOperationsAborted = {result.Aborted}");
            Log($"  PostDeleteItem: moved {moved}, destroyed {destroyed}, failed {failed}; items {paths.Length}, still on disk {paths.Count(Exists)}");
            recycled.AddRange(paths.Where(p => !Exists(p)).Select(Path.GetFileName)!);
        }

        Log($"S2 --explorer, root = {root}");

        // E0. The user's setting, as File Explorer reads it (read only).
        bool noConfirm = NoConfirmRecycle();
        Log($"E0. SHGetSetSettings(SSF_NOCONFIRMRECYCLE): fNoConfirmRecycle = {noConfirm} (delete confirmation {(noConfirm ? "OFF" : "ON")})");

        // E1. Without FOF_NOCONFIRMATION: does Windows ask, regardless of the setting? Answer "No".
        if (Wanted("e1"))
        {
            Scenario("E1 recycle, no FOF_NOCONFIRMATION, answer No", AsExplorer, [NewFile("e1.txt")], No);
        }

        // E2. With FOF_NOCONFIRMATION (File Explorer with confirmation off): no question, goes to the Recycle Bin.
        if (Wanted("e2"))
        {
            Scenario("E2 recycle + FOF_NOCONFIRMATION, no answer", AsExplorer | FILEOPERATION_FLAGS.FOF_NOCONFIRMATION, [NewFile("e2.txt")], null);
        }

        // E3. Path >= 260: Windows must ask "Delete permanently?" even with FOF_NOCONFIRMATION. Answer "No".
        if (Wanted("e3"))
        {
            var deep = root;
            while (deep.Length < 300)
            {
                deep = Path.Combine(deep, new string('d', 40));
            }

            Directory.CreateDirectory(deep);
            var longFile = Path.Combine(deep, $"FsmSpike-{guid}-e3-long.txt");
            File.WriteAllBytes(longFile, new byte[64]);
            Log("");
            Log($"E3 file path length = {longFile.Length}");
            Scenario("E3 long path, recycle + FOF_NOCONFIRMATION, answer No", AsExplorer | FILEOPERATION_FLAGS.FOF_NOCONFIRMATION, [longFile], No);
        }

        // E3u. The same folder via \\localhost\C$ (a network path has no Recycle Bin): Windows must ask "Delete permanently?". Answer "No".
        if (Wanted("e3u"))
        {
            var local = NewFile("e3v-unc.txt");
            var unc = uncRoot + local[root.Length..];
            Log("");
            Log($"E3v UNC path: {unc}");
            Scenario("E3v UNC, recycle without FOF_NOCONFIRMATION, answer No", AsExplorer, [unc], No);
            Log($"  local file still on disk: {File.Exists(local)}");
            local = NewFile("e3u-unc.txt");
            unc = uncRoot + local[root.Length..];
            Scenario("E3u UNC, recycle + FOF_NOCONFIRMATION, answer No", AsExplorer | FILEOPERATION_FLAGS.FOF_NOCONFIRMATION, [unc], No);
            Log($"  local file still on disk: {File.Exists(local)}");
        }

        // E4. Locked file + free file: Windows "File in use" window, answer "Skip": the other one is deleted.
        if (Wanted("e4"))
        {
            var locked = NewFile("e4-locked.txt");
            var free = NewFile("e4-free.txt");
            using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Scenario("E4 locked + free, recycle + FOF_NOCONFIRMATION, answer Skip", AsExplorer | FILEOPERATION_FLAGS.FOF_NOCONFIRMATION, [locked, free], Skip);
            }
        }

        // E5. Many items: cancel in the Windows progress window; PostDeleteItem must match what is gone.
        if (Wanted("e5"))
        {
            var many = Enumerable.Range(0, 400).Select(i => NewFile($"e5-{i:D3}.bin", 256 * 1024)).ToArray();
            Scenario("E5 400 files, recycle + FOF_NOCONFIRMATION, answer Cancel in progress", AsExplorer | FILEOPERATION_FLAGS.FOF_NOCONFIRMATION, many, Cancel, marker: "e5-");
        }

        Log("");
        Log($"Recycle Bin received {recycled.Count} spike items (FsmSpike-{guid}-*):");
        foreach (var name in recycled)
        {
            Log("  " + name);
        }

        var reportPath = Path.Combine(Environment.CurrentDirectory, $"s2-explorer-report-{guid}.txt");
        File.WriteAllText(reportPath, report.ToString());
        Console.WriteLine($"Report: {reportPath}");
        Directory.Delete(root, recursive: true);
        Console.WriteLine($"Removed {root}");
        return 0;
    }

    private static bool Exists(string p) => File.Exists(p) || Directory.Exists(p);

    private static string Shorten(string s) => s.Length <= 160 ? s : s[..70] + "…" + s[^80..];

    private static unsafe bool NoConfirmRecycle()
    {
        SHELLSTATEA state = default;
        PInvoke.SHGetSetSettings(&state, SSF_MASK.SSF_NOCONFIRMRECYCLE, false);
        return state.fNoConfirmRecycle;
    }

    /// <summary>Watches top-level windows of this process via UI Automation, logs them and presses the answer button once.</summary>
    private sealed class DialogResponder : IDisposable
    {
        private readonly string[]? _answer;
        private readonly string? _marker;
        private readonly CancellationTokenSource _cts = new();
        private readonly Thread _thread;
        private readonly HashSet<string> _seen = [];
        private bool _answered;

        public DialogResponder(string[]? answer, string? marker)
        {
            _answer = answer;
            _marker = marker;
            _thread = new Thread(Loop) { IsBackground = true };
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();
        }

        public IReadOnlyCollection<string> Seen
        {
            get
            {
                lock (_seen)
                {
                    return [.. _seen];
                }
            }
        }

        public void Stop()
        {
            _cts.Cancel();
            _thread.Join();
        }

        public void Dispose() => _cts.Dispose();

        private void Loop()
        {
            var pid = Environment.ProcessId;
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    var windows = AutomationElement.RootElement.FindAll(
                        TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, pid));
                    foreach (AutomationElement w in windows)
                    {
                        Inspect(w);
                    }
                }
                catch (ElementNotAvailableException)
                {
                }
                catch (InvalidOperationException)
                {
                }

                Thread.Sleep(150);
            }
        }

        private void Inspect(AutomationElement window)
        {
            var title = window.Current.Name;
            var cls = window.Current.ClassName;
            var texts = new List<string>();
            var buttons = new List<AutomationElement>();
            foreach (AutomationElement e in window.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                var type = e.Current.ControlType;
                var name = e.Current.Name;
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                if (type == ControlType.Button)
                {
                    buttons.Add(e);
                    texts.Add($"[{name}]");
                }
                else if (type == ControlType.Text)
                {
                    texts.Add(name.Length > 90 ? name[..90] + "…" : name);
                }
            }

            lock (_seen)
            {
                _seen.Add($"class='{cls}' title='{title}' :: {string.Join(" | ", texts.Distinct())}");
            }

            if (_answered || _answer is null || (_marker is not null && !texts.Any(t => t.Contains(_marker, StringComparison.Ordinal))))
            {
                return;
            }

            foreach (var b in buttons)
            {
                var name = b.Current.Name.Replace("&", string.Empty, StringComparison.Ordinal).Trim();
                if (_answer.Any(a => name.Equals(a, StringComparison.OrdinalIgnoreCase))
                    && b.TryGetCurrentPattern(InvokePattern.Pattern, out var pattern))
                {
                    _answered = true;
                    lock (_seen)
                    {
                        _seen.Add($"  -> pressed [{name}] in '{title}'");
                    }

                    ((InvokePattern)pattern).Invoke();
                    return;
                }
            }
        }
    }
}
