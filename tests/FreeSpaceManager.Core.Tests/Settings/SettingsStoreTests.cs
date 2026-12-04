using FreeSpaceManager.Core.Settings;

namespace FreeSpaceManager.Core.Tests.Settings;

/// <summary>Tests in the temporary folder <c>%TEMP%\FsmTest-&lt;GUID&gt;</c> (AGENTS.md), deleted after the test.</summary>
[TestClass]
public sealed class SettingsStoreTests
{
    private string _dir = string.Empty;

    [TestInitialize]
    public void Init()
    {
        _dir = Path.Combine(Path.GetTempPath(), "FsmTest-" + Guid.NewGuid().ToString("D"));
        Directory.CreateDirectory(_dir);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static readonly WindowSettings SampleWindow = new()
    {
        X = 100.5,
        Y = 50,
        Width = 1280,
        Height = 800,
        IsMaximized = true,
        TreePaneWidth = 300,
        DetailsPaneWidth = 400,
    };

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-03")]
    public void Load_Missing_ReturnsDefaults()
    {
        var store = new SettingsStore(Path.Combine(_dir, "sub"));
        var result = store.Load();
        Assert.AreEqual(SettingsLoadStatus.Missing, result.Status);
        Assert.AreEqual(AppSettings.CurrentSchemaVersion, result.Settings.SchemaVersion);
        Assert.IsNull(result.Settings.Window);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-01")]
    public void SaveThenLoad_RoundTripsWindowInDip()
    {
        var store = new SettingsStore(Path.Combine(_dir, "data"));
        Assert.IsTrue(store.Save(new AppSettings { Window = SampleWindow }));

        var result = store.Load();
        Assert.AreEqual(SettingsLoadStatus.Loaded, result.Status);
        Assert.AreEqual(SampleWindow, result.Settings.Window);
        string json = File.ReadAllText(store.FilePath);
        Assert.Contains("\"schemaVersion\": 1", json);
        Assert.AreEqual(1, Directory.GetFiles(store.Directory).Length, "temporary file must not remain");
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-03")]
    [DataRow("{ not json")]
    [DataRow("null")]
    [DataRow("{\"schemaVersion\": 0}")]
    [DataRow("{\"schemaVersion\": \"x\"}")]
    public void Load_Corrupt_RenamesToBak_AndReturnsDefaults(string content)
    {
        var store = new SettingsStore(_dir);
        File.WriteAllText(store.FilePath, content);

        var result = store.Load();
        Assert.AreEqual(SettingsLoadStatus.CorruptReset, result.Status);
        Assert.IsNull(result.Settings.Window);
        Assert.IsFalse(File.Exists(store.FilePath));
        Assert.AreEqual(content, File.ReadAllText(store.BackupPath));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-03")]
    public void Load_NewerSchema_ReadsKnownFields()
    {
        var store = new SettingsStore(_dir);
        File.WriteAllText(store.FilePath, "{\"schemaVersion\": 7, \"futureField\": 1, \"window\": {\"width\": 900, \"height\": 600}}");
        var result = store.Load();
        Assert.AreEqual(SettingsLoadStatus.Loaded, result.Status);
        Assert.AreEqual(900, result.Settings.Window!.Width);
        Assert.AreEqual(WindowSettings.DefaultTreePaneWidth, result.Settings.Window.TreePaneWidth);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-03")]
    public void Load_LockedFile_ReadFailed_FileUntouched()
    {
        var store = new SettingsStore(_dir);
        File.WriteAllText(store.FilePath, "{}");
        using (new FileStream(store.FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var result = store.Load();
            Assert.AreEqual(SettingsLoadStatus.ReadFailed, result.Status);
        }

        Assert.IsTrue(File.Exists(store.FilePath));
        Assert.IsFalse(File.Exists(store.BackupPath));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-03")]
    public void Save_RetriesThreeTimes_WhenTargetLocked()
    {
        int delays = 0;
        var store = new SettingsStore(_dir, _ => delays++);
        File.WriteAllText(store.FilePath, "{}");
        using (new FileStream(store.FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.IsFalse(store.Save(new AppSettings { Window = SampleWindow }));
        }

        Assert.AreEqual(2, delays);
        Assert.AreEqual("{}", File.ReadAllText(store.FilePath), "last good file is kept");
        Assert.AreEqual(1, Directory.GetFiles(_dir).Length, "temporary files are cleaned up");
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-03")]
    public void Save_LastWriterWins()
    {
        var a = new SettingsStore(_dir);
        var b = new SettingsStore(_dir);
        a.Save(new AppSettings { Window = SampleWindow with { Width = 1000 } });
        b.Save(new AppSettings { Window = SampleWindow with { Width = 2000 } });
        Assert.AreEqual(2000, a.Load().Settings.Window!.Width);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-03")]
    public void Constructor_RejectsEmptyDirectory()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new SettingsStore(string.Empty));
    }
}
