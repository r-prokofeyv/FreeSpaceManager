using System.Diagnostics;
using System.Windows.Automation;

namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// The built app running on its own temporary folder <c>%TEMP%\FsmTest-&lt;GUID&gt;</c> (FR-INT-01: the path is an argument).
/// Nothing is deleted through the app; the folder is removed in <see cref="Dispose"/>.
/// </summary>
internal sealed class AppSession : IDisposable
{
    public const string Subfolder = "delta";
    public const string ContentList = "ContentList";
    public const string FolderTree = "FolderTree";
    public const string LargeFilesList = "LargeFilesList";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
    private static readonly string[] DeleteItems = ["ContentMenuDelete", "TreeMenuDelete", "LargeFilesMenuDelete"];

    private static readonly OrCondition RowCondition = new(
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataItem));

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "FsmTest-" + Guid.NewGuid().ToString("D"));
    private readonly Process _process;
    private readonly AutomationElement _window;

    /// <param name="files">File names; each next file is smaller, so "Contents" shows them in this order.</param>
    public AppSession(params string[] files)
    {
        Mouse.UsePhysicalPixels();
        Directory.CreateDirectory(Path.Combine(_folder, Subfolder));
        for (int i = 0; i < files.Length; i++)
        {
            File.WriteAllBytes(Path.Combine(_folder, files[i]), new byte[(files.Length - i) * 100_000]);
        }

        _process = Process.Start(new ProcessStartInfo(FindExe(), [_folder]) { UseShellExecute = false })!;
        try
        {
            _window = WaitFor(
                () => AutomationElement.RootElement.FindFirst(
                    TreeScope.Children,
                    new PropertyCondition(AutomationElement.ProcessIdProperty, _process.Id)),
                "main window");
            Mouse.BringToTop(_window.Current.NativeWindowHandle);
            foreach (string file in files)
            {
                Row(ContentList, file);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Title of the "Selected" card: what the file actions apply to.</summary>
    public string CardTitle => ById("SelectionTitle").Current.Name;

    public bool IsSelected(string file, string list = ContentList) => ((SelectionItemPattern)Row(list, file).GetCurrentPattern(SelectionItemPattern.Pattern)).Current.IsSelected;

    public void Click(string file, string list = ContentList)
    {
        PointAt(list, file);
        Mouse.LeftClick();
        Settle();
    }

    public void ControlClick(string file)
    {
        Mouse.KeyDown(Mouse.Control);
        try
        {
            Click(file);
        }
        finally
        {
            Mouse.KeyRelease(Mouse.Control);
        }
    }

    /// <summary>Right click on the row; returns when the context menu is open.</summary>
    public void RightClick(string file, string list = ContentList)
    {
        PointAt(list, file);
        Mouse.RightClick();
        WaitFor(MenuItem, "context menu");
        Settle();
    }

    public void CloseMenu()
    {
        Mouse.KeyDown(Mouse.Escape);
        Mouse.KeyRelease(Mouse.Escape);
        WaitFor(() => MenuItem() is null ? _window : null, "context menu closed");
        Settle();
    }

    /// <summary>"Delete" of an open context menu; a menu may live in a separate popup window of the process.</summary>
    private AutomationElement? MenuItem() => AutomationElement.RootElement
        .FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, _process.Id))
        .Cast<AutomationElement>()
        .SelectMany(window => DeleteItems.Select(id => window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id))))
        .FirstOrDefault(item => item is not null);

    /// <summary>Opens a details tab and waits until the user could see it.</summary>
    public void SelectTab(string automationId)
    {
        ((SelectionItemPattern)ById(automationId).GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
        Settle();
    }

    /// <summary>Ctrl+Down moves the keyboard focus to the next row without selecting it, then Shift+F10 opens the menu.</summary>
    public void OpenMenuOnNextRowByKeyboard()
    {
        Mouse.KeyDown(Mouse.Control);
        Mouse.Press(Mouse.Down);
        Mouse.KeyRelease(Mouse.Control);
        Settle();
        Mouse.KeyDown(Mouse.Shift);
        Mouse.Press(Mouse.F10);
        Mouse.KeyRelease(Mouse.Shift);
        WaitFor(MenuItem, "context menu");
        Settle();
    }

    public bool FileExists(string file) => File.Exists(Path.Combine(_folder, file));

    /// <summary>Del; returns when the app's own question is open.</summary>
    public void PressDelete()
    {
        Mouse.Press(Mouse.Delete);
        ById("PrimaryButton");
        Settle();
    }

    /// <summary>"Cancel" of the app's dialog.</summary>
    public void CancelDialog()
    {
        ((InvokePattern)ById("CloseButton").GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Settle();
    }

    public void Dispose()
    {
        if (!_process.HasExited)
        {
            _process.CloseMainWindow();
            if (!_process.WaitForExit(TimeSpan.FromSeconds(10)))
            {
                _process.Kill();
                _process.WaitForExit();
            }
        }

        _process.Dispose();

        // An antivirus/indexer may briefly hold just-written files.
        for (int attempt = 1; Directory.Exists(_folder); attempt++)
        {
            try
            {
                Directory.Delete(_folder, recursive: true);
            }
            catch (Exception ex) when (attempt < 20 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }

    private AutomationElement ById(string automationId) => WaitFor(
        () => _window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, automationId)),
        automationId);

    /// <summary>
    /// A list row: its accessible name starts with "name, " (NFR-A11Y-01); a table row is named "Row N", so it is found by
    /// the text of its name cell.
    /// </summary>
    private AutomationElement Row(string list, string name) => WaitFor(
        () => ById(list)
            .FindAll(TreeScope.Descendants, RowCondition)
            .Cast<AutomationElement>()
            .FirstOrDefault(row => row.Current.Name.StartsWith(name + ",", StringComparison.Ordinal)
                || row.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name)) is not null),
        $"row {name} in {list}");

    /// <summary>Moves the cursor over the row and makes sure the tested app is under it before anything is clicked.</summary>
    private void PointAt(string list, string file)
    {
        var bounds = Row(list, file).Current.BoundingRectangle;
        var point = new System.Windows.Point(bounds.Left + (bounds.Width / 3), bounds.Top + (bounds.Height / 2));
        Assert.AreEqual(_process.Id, AutomationElement.FromPoint(point).Current.ProcessId, "Another window covers the tested app.");
        Mouse.MoveTo(point);
        Thread.Sleep(100);
    }

    /// <summary>Lets the app process the input; there is no event to wait for when "nothing changes" is the expectation.</summary>
    private static void Settle() => Thread.Sleep(700);

    private static T WaitFor<T>(Func<T?> find, string what)
        where T : class
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < Timeout)
        {
            if (find() is { } found)
            {
                return found;
            }

            Thread.Sleep(100);
        }

        throw new TimeoutException("Not found: " + what);
    }

    private static string FindExe()
    {
        if (Environment.GetEnvironmentVariable("FSM_APP_EXE") is { Length: > 0 } path)
        {
            return path;
        }

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "FreeSpaceManager.slnx")))
        {
            root = root.Parent;
        }

        Assert.IsNotNull(root, "Repository root not found; set FSM_APP_EXE.");
        string configuration = AppContext.BaseDirectory.Contains(@"\Release\", StringComparison.OrdinalIgnoreCase) ? "Release" : "Debug";
        string exe = Path.Combine(
            root.FullName,
            @"src\FreeSpaceManager.App\bin\x64",
            configuration,
            @"net10.0-windows10.0.26100.0\win-x64\FreeSpaceManager.exe");
        Assert.IsTrue(File.Exists(exe), "Build the app first: " + exe);
        return exe;
    }
}
