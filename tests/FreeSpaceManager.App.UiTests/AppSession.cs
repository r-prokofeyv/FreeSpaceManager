using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows.Automation;

namespace FreeSpaceManager.App.UiTests;

/// <summary>
/// The built app scanning a test folder (FR-INT-01: the path is an argument). Owns the folder when created from file names
/// (<c>%TEMP%\FsmTest-&lt;GUID&gt;</c>, removed in <see cref="Dispose"/>); otherwise the test owns its <see cref="TestFolder"/>.
/// </summary>
internal sealed class AppSession : IDisposable
{
    public const string Subfolder = "delta";
    public const string ContentList = "ContentList";
    public const string FolderTree = "FolderTree";
    public const string LargeFilesList = "LargeFilesList";
    public const string ExtensionsList = "ExtensionsList";
    public const string CategoriesList = "CategoriesList";

    /// <summary>The five selection actions of the title bar (UX-02).</summary>
    public static readonly string[] CommandButtons = ["CommandOpen", "CommandShowInExplorer", "CommandCopyPath", "CommandProperties", "CommandDelete"];

    /// <summary>The five items of the object menu of "Contents" (FR-VIZ-08).</summary>
    public static readonly string[] ContentMenuItems = ["ContentMenuOpen", "ContentMenuShowInExplorer", "ContentMenuCopyPath", "ContentMenuDelete", "ContentMenuProperties"];

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
    private static readonly string[] DeleteItems = ["ContentMenuDelete", "TreeMenuDelete", "LargeFilesMenuDelete", "ChartMenuDelete"];

    private static readonly PropertyCondition RowCondition = new(AutomationElement.ControlTypeProperty, ControlType.ListItem);

    private readonly string? _ownFolder;
    private readonly Process _process;
    private readonly string _scanPath;
    private readonly AutomationElement _window;

    /// <param name="files">File names; each next file is smaller, so "Contents" shows them in this order.</param>
    public AppSession(params string[] files)
        : this(CreateOwnFolder(files), ownsFolder: true)
    {
        foreach (string file in files)
        {
            Row(ContentList, file);
        }
    }

    /// <param name="scanPath">What the app scans: a <see cref="TestFolder"/> path (local, UNC or on a removable drive).</param>
    public static AppSession Scan(string scanPath) => new(scanPath, ownsFolder: false);

    private AppSession(string scanPath, bool ownsFolder)
    {
        RequireUiTests();
        Mouse.UsePhysicalPixels();
        _ownFolder = ownsFolder ? scanPath : null;
        _scanPath = scanPath;
        _process = Process.Start(new ProcessStartInfo(FindExe(), [scanPath]) { UseShellExecute = false })!;
        try
        {
            _window = WaitFor(
                () => AutomationElement.RootElement.FindFirst(
                    TreeScope.Children,
                    new PropertyCondition(AutomationElement.ProcessIdProperty, _process.Id)),
                "main window");
            WaitFor(() => Find(ContentList), "results screen");
            BringToTop();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>UI tests need an interactive desktop and move the mouse: opt-in.</summary>
    public static void RequireUiTests()
    {
        if (Environment.GetEnvironmentVariable("FSM_UI_TESTS") != "1")
        {
            Assert.Inconclusive("UI tests need an interactive desktop and move the mouse: set FSM_UI_TESTS=1.");
        }
    }

    /// <summary>
    /// What the status bar names as selected, that is, what the file actions apply to (UX-02): the item's name, or the path of
    /// the scanned folder. The pointer is moved off first: the status bar names what is under it otherwise.
    /// </summary>
    public string SelectedName()
    {
        PointAtChartCorner();
        string path = ById("StatusName").Current.Name;
        return path == _scanPath ? path : Path.GetFileName(path);
    }

    /// <summary>Chart center (UX-06): the current folder, its size and file count.</summary>
    public string FocusName => ById("FocusName").Current.Name;

    /// <summary>Waits until the current folder (the focus) is <paramref name="name"/>.</summary>
    public void WaitFocus(string name, TimeSpan? timeout = null) =>
        WaitFor(() => FocusName == name ? name : null, $"focus {name}", timeout);

    public string FocusSize => ById("FocusSize").Current.Name;

    public string FocusFiles => ById("FocusFiles").Current.Name;

    public bool IsSelected(string file, string list = ContentList) => ((SelectionItemPattern)Row(list, file).GetCurrentPattern(SelectionItemPattern.Pattern)).Current.IsSelected;

    /// <summary>The row is in the list right now (no waiting).</summary>
    public bool HasRow(string list, string name) => FindRow(list, name) is not null;

    /// <summary>Waits until the row leaves the list.</summary>
    public void WaitRowGone(string list, string name) => WaitFor(() => FindRow(list, name) is null ? _window : null, $"row {name} gone from {list}");

    /// <summary>Accessible name of a row: "name, size, …" (NFR-A11Y-01).</summary>
    public string RowText(string list, string name) => Row(list, name).Current.Name;

    /// <summary>Names of the rows the list has realized, top to bottom.</summary>
    public IReadOnlyList<string> RowNames(string list) =>
    [
        .. ById(list).FindAll(TreeScope.Descendants, RowCondition).Cast<AutomationElement>()
            .OrderBy(row => row.Current.BoundingRectangle.Top)
            .Select(row => row.Current.Name),
    ];

    /// <summary>An element with this AutomationId is shown right now: a closed InfoBar or a collapsed control is not in the tree.</summary>
    public bool IsShown(string automationId) => Find(automationId) is not null;

    public void WaitShown(string automationId, TimeSpan timeout) => WaitFor(() => Find(automationId), automationId, timeout);

    public void WaitHidden(string automationId) => WaitFor(() => Find(automationId) is null ? _window : null, automationId + " hidden");

    public bool IsEnabled(string automationId) => ById(automationId).Current.IsEnabled;

    public string HelpText(string automationId) => ById(automationId).Current.HelpText;

    /// <summary>Texts inside an element (an InfoBar, a button with a label), joined with ", ".</summary>
    public string Texts(string automationId) => TextsOf(ById(automationId));

    /// <summary>Rows of the list as the user reads them, top to bottom: their texts joined with ", ".</summary>
    public IReadOnlyList<string> RowTexts(string list) =>
    [
        .. ById(list).FindAll(TreeScope.Descendants, RowCondition).Cast<AutomationElement>()
            .Where(row => !row.Current.IsOffscreen)
            .OrderBy(row => row.Current.BoundingRectangle.Top)
            .Select(TextsOf),
    ];

    private static string TextsOf(AutomationElement element) => string.Join(
        ", ",
        element.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
            .Cast<AutomationElement>().Select(text => text.Current.Name).Where(name => name.Length > 0));

    /// <summary>Invokes an item of the open context menu (it lives in a popup window of the process).</summary>
    public void InvokeMenuItem(string automationId)
    {
        var item = WaitFor(() => InAppWindows(new PropertyCondition(AutomationElement.AutomationIdProperty, automationId)), automationId);
        ((InvokePattern)item.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Settle();
    }

    /// <summary>
    /// Invokes a button (or selects a segment of a switch) through UI Automation: works when the window is in the background too.
    /// </summary>
    public void Invoke(string automationId)
    {
        var element = ById(automationId);
        if (element.TryGetCurrentPattern(InvokePattern.Pattern, out object invoke))
        {
            ((InvokePattern)invoke).Invoke();
        }
        else
        {
            ((SelectionItemPattern)element.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
        }

        Settle();
    }

    /// <summary>Chooses an option of the open flyout (e.g. a size of "Files") by the beginning of its name.</summary>
    public void SelectInFlyout(string namePrefix)
    {
        var option = WaitFor(
            () => AutomationElement.RootElement
                .FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, _process.Id))
                .Cast<AutomationElement>()
                .SelectMany(window => window
                    .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton))
                    .Cast<AutomationElement>())
                .FirstOrDefault(button => button.Current.Name.StartsWith(namePrefix, StringComparison.Ordinal)),
            "option " + namePrefix);
        var bounds = option.Current.BoundingRectangle;
        PointAt(new System.Windows.Point(bounds.Left + (bounds.Width / 3), bounds.Top + (bounds.Height / 2)));
        Mouse.LeftClick();
        Settle();
    }

    public void Click(string file, string list = ContentList)
    {
        PointAt(list, file);
        Mouse.LeftClick();
        Settle();
    }

    /// <summary>
    /// A single click first (it may only activate the window, and then the double click is not recognized), then a quick
    /// double click on the same point.
    /// </summary>
    public void DoubleClick(string file, string list = ContentList)
    {
        Click(file, list);
        PointAt(list, file);
        Mouse.LeftClick();
        Thread.Sleep(30);
        Mouse.LeftClick();
        Settle();
    }

    public void ControlClick(string file, string list = ContentList)
    {
        Mouse.KeyDown(Mouse.Control);
        try
        {
            Click(file, list);
        }
        finally
        {
            Mouse.KeyRelease(Mouse.Control);
        }
    }

    /// <summary>Chooses an order in a sort menu (FR-LIST-02, FR-LIST-04).</summary>
    public void Sort(string menuButtonId, string itemId)
    {
        Invoke(menuButtonId);
        InvokeMenuItem(itemId);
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
        Press(Mouse.Escape);
        WaitFor(() => MenuItem() is null ? _window : null, "context menu closed");
        Settle();
    }

    /// <summary>Enabled state of the items of the open context menu, by AutomationId.</summary>
    public IReadOnlyDictionary<string, bool> MenuItemsEnabled(IEnumerable<string> ids) => ids.ToDictionary(
        id => id,
        id => WaitFor(() => InAppWindows(new PropertyCondition(AutomationElement.AutomationIdProperty, id)), id).Current.IsEnabled);

    /// <summary>"Delete" of an open context menu; a menu may live in a separate popup window of the process.</summary>
    private AutomationElement? MenuItem() => DeleteItems
        .Select(id => InAppWindows(new PropertyCondition(AutomationElement.AutomationIdProperty, id)))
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
        OpenMenuByKeyboard();
    }

    /// <summary>Ctrl+A in the focused list.</summary>
    public void SelectAll()
    {
        BringToTop();
        Mouse.KeyDown(Mouse.Control);
        Mouse.Press(Mouse.A);
        Mouse.KeyRelease(Mouse.Control);
        Settle();
    }

    public void Press(byte key)
    {
        BringToTop();
        Mouse.Press(key);
        Settle();
    }

    public bool FileExists(string file) => _ownFolder is not null && File.Exists(Path.Combine(_ownFolder, file));

    /// <summary>Del; returns when the app's own question is open.</summary>
    public void PressDelete()
    {
        Mouse.Press(Mouse.Delete);
        ById("PrimaryButton");
        Settle();
    }

    /// <summary>The app's question is open (ADR-019).</summary>
    public bool IsDialogOpen => Find("PrimaryButton") is not null;

    /// <summary>"Cancel" of the app's dialog.</summary>
    public void CancelDialog() => Invoke("CloseButton");

    /// <summary>
    /// Del and "Delete" in the app's question (ADR-019). With the Windows confirmation on Windows asks instead, which these
    /// tests do not answer: they need it off.
    /// </summary>
    public void DeleteSelection()
    {
        if (WindowsShell.ConfirmsRecycle)
        {
            Assert.Inconclusive("The Windows delete confirmation is on: these tests answer the app's question (ADR-019), turn it off.");
        }

        PressDelete();
        Invoke("PrimaryButton");
    }

    /// <summary>
    /// Waits for a Windows window of the deletion (IFileOperation, ADR-017) that has a button with one of the AutomationIds
    /// <paramref name="buttons"/> (names follow the Windows language, ids do not); such windows are top-level windows of the
    /// app process.
    /// </summary>
    public AutomationElement WaitWindowsButton(TimeSpan timeout, params string[] buttons)
    {
        var condition = new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new OrCondition([.. buttons.Select(b => new PropertyCondition(AutomationElement.AutomationIdProperty, b)), Condition.FalseCondition]));
        try
        {
            return WaitFor(() => OtherWindows().Select(w => w.FindFirst(TreeScope.Descendants, condition)).FirstOrDefault(b => b is not null), "Windows button " + string.Join("/", buttons), timeout);
        }
        catch (TimeoutException ex)
        {
            throw new TimeoutException(ex.Message + Environment.NewLine + DumpWindows(), ex);
        }
    }

    public static void PressButton(AutomationElement button)
    {
        if (button.TryGetCurrentPattern(InvokePattern.Pattern, out object pattern))
        {
            ((InvokePattern)pattern).Invoke();
        }
        else
        {
            var bounds = button.Current.BoundingRectangle;
            Mouse.MoveTo(new System.Windows.Point(bounds.Left + (bounds.Width / 2), bounds.Top + (bounds.Height / 2)));
            Mouse.LeftClick();
        }

        Settle();
    }

    /// <summary>Top-level windows of the app process other than the main window, and dialogs inside it.</summary>
    private List<AutomationElement> OtherWindows()
    {
        int main = _window.Current.NativeWindowHandle;
        var processWindows = AutomationElement.RootElement
            .FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, _process.Id))
            .Cast<AutomationElement>()
            .Where(w => w.Current.NativeWindowHandle != main);
        var ownedDialogs = _window
            .FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window))
            .Cast<AutomationElement>();
        return [.. processWindows, .. ownedDialogs];
    }

    /// <summary>For a failure message: what windows the app has and what is in them.</summary>
    public string DumpWindows()
    {
        var text = new StringBuilder();
        foreach (var window in OtherWindows())
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Window '{window.Current.Name}' class={window.Current.ClassName}");
            foreach (AutomationElement e in window.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  {e.Current.ControlType.ProgrammaticName} id='{e.Current.AutomationId}' name='{e.Current.Name}'");
            }
        }

        return text.Length == 0 ? "(no other windows)" : text.ToString();
    }

    /// <summary>The window is the foreground (active) one: only an active window polls the volume (ARC-07).</summary>
    public bool IsForeground => Mouse.ForegroundWindow == _window.Current.NativeWindowHandle;

    public void BringToTop() => Mouse.BringToTop(_window.Current.NativeWindowHandle);

    public void Minimize() => Mouse.Minimize(_window.Current.NativeWindowHandle);

    /// <summary>Restores and activates the window: the volume is probed on activation (ARC-07).</summary>
    public void Restore()
    {
        Mouse.Restore(_window.Current.NativeWindowHandle);
        BringToTop();
    }

    /// <summary>The start screen is shown (UX-03), e.g. after F5 on a vanished volume.</summary>
    public bool IsStartScreen => Find("PathBox") is not null;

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
        for (int attempt = 1; _ownFolder is not null && Directory.Exists(_ownFolder); attempt++)
        {
            try
            {
                Directory.Delete(_ownFolder, recursive: true);
            }
            catch (Exception ex) when (attempt < 20 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }

    private static string CreateOwnFolder(string[] files)
    {
        RequireUiTests();
        string folder = Path.Combine(Path.GetTempPath(), "FsmTest-" + Guid.NewGuid().ToString("D"));
        Directory.CreateDirectory(Path.Combine(folder, Subfolder));
        for (int i = 0; i < files.Length; i++)
        {
            File.WriteAllBytes(Path.Combine(folder, files[i]), new byte[(files.Length - i) * 100_000]);
        }

        return folder;
    }

    private AutomationElement? Find(string automationId) =>
        _window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, automationId));

    /// <summary>Searches every top-level window of the process: menus and dialogs may be popups.</summary>
    private AutomationElement? InAppWindows(Condition condition) => AutomationElement.RootElement
        .FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, _process.Id))
        .Cast<AutomationElement>()
        .Select(window => window.FindFirst(TreeScope.Descendants, condition))
        .FirstOrDefault(item => item is not null);

    private AutomationElement ById(string automationId) => WaitFor(() => Find(automationId), automationId);

    /// <summary>A list row: its accessible name starts with "name, " (NFR-A11Y-01), or one of its texts is the name.</summary>
    private AutomationElement Row(string list, string name) => WaitFor(() => FindRow(list, name), $"row {name} in {list}");

    private AutomationElement? FindRow(string list, string name) => ById(list)
        .FindAll(TreeScope.Descendants, RowCondition)
        .Cast<AutomationElement>()
        .FirstOrDefault(row => row.Current.Name.StartsWith(name + ",", StringComparison.Ordinal)
            || row.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, name)) is not null);

    /// <summary>Moves the cursor over the row and makes sure the tested app is under it before anything is clicked.</summary>
    private void PointAt(string list, string file)
    {
        var bounds = Row(list, file).Current.BoundingRectangle;
        PointAt(new System.Windows.Point(bounds.Left + (bounds.Width / 3), bounds.Top + (bounds.Height / 2)));
    }

    /// <summary>Moves the cursor to <paramref name="point"/> once the tested app is under it.</summary>
    private void PointAt(System.Windows.Point point)
    {
        Assert.AreEqual(_process.Id, AutomationElement.FromPoint(point).Current.ProcessId, "Another window covers the tested app.");
        Mouse.MoveTo(point);
        Thread.Sleep(100);
    }

    /// <summary>
    /// A point of the sunburst (SunburstGeometry.Fit, ARC-08): <paramref name="angle"/> degrees clockwise from 12 o'clock, in
    /// the middle of ring <paramref name="ring"/> (0 — the center circle). Padding and DPI are approximated: the middle of a ring
    /// is far from its edges.
    /// </summary>
    public System.Windows.Point ChartPoint(double angle, int ring)
    {
        var bounds = ById("SunburstCanvas").Current.BoundingRectangle;
        double radius = (Math.Min(bounds.Width, bounds.Height) / 2) - 10;
        double center = radius * 0.3;
        double r = ring == 0 ? 0 : center + ((ring - 0.5) * (radius - center) / 5);
        double a = angle * Math.PI / 180;
        return new System.Windows.Point(
            bounds.Left + (bounds.Width / 2) + (r * Math.Sin(a)),
            bounds.Top + (bounds.Height / 2) - (r * Math.Cos(a)));
    }

    /// <summary>A click on the chart (FR-VIZ-04); <paramref name="clicks"/> 2 — a quick double click.</summary>
    public void ClickChart(double angle, int ring, int clicks = 1)
    {
        PointAt(ChartPoint(angle, ring));
        for (int i = 0; i < clicks; i++)
        {
            Mouse.LeftClick();
        }

        Settle();
    }

    /// <summary>The pointer to the chart's empty corner: no hover, so the status bar shows the selection (UX-02).</summary>
    public void PointAtChartCorner()
    {
        var bounds = ById("SunburstCanvas").Current.BoundingRectangle;
        PointAt(new System.Windows.Point(bounds.Left + 3, bounds.Top + 3));
        Settle();
    }

    /// <summary>Shift+F10 in the focused control; returns when the context menu is open.</summary>
    public void OpenMenuByKeyboard()
    {
        BringToTop();
        Mouse.KeyDown(Mouse.Shift);
        Mouse.Press(Mouse.F10);
        Mouse.KeyRelease(Mouse.Shift);
        WaitFor(MenuItem, "context menu");
        Settle();
    }

    /// <summary>A right click on the chart (FR-VIZ-08); returns when the context menu is open.</summary>
    public void RightClickChart(double angle, int ring)
    {
        PointAt(ChartPoint(angle, ring));
        Mouse.RightClick();
        WaitFor(MenuItem, "context menu");
        Settle();
    }

    /// <summary>
    /// The rings are drawn: of 72 points round the middle of ring 1, most differ from the chart's empty corner.
    /// </summary>
    public bool IsChartDrawn()
    {
        var bounds = ById("SunburstCanvas").Current.BoundingRectangle;
        uint background = Screen.Pixel((int)bounds.Left + 3, (int)bounds.Top + 3);
        int drawn = 0;
        for (int angle = 0; angle < 360; angle += 5)
        {
            var p = ChartPoint(angle + 2.5, 1);
            if (Screen.Pixel((int)p.X, (int)p.Y) != background)
            {
                drawn++;
            }
        }

        return drawn > 36;
    }

    /// <summary>Lets the app process the input; there is no event to wait for when "nothing changes" is the expectation.</summary>
    public static void Settle() => Thread.Sleep(700);

    public static T WaitFor<T>(Func<T?> find, string what, TimeSpan? timeout = null)
        where T : class
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < (timeout ?? Timeout))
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
