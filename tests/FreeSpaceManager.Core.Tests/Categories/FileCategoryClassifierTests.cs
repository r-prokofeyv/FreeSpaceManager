using FreeSpaceManager.Core.Categories;
using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Categories;

[TestClass]
public sealed class FileCategoryClassifierTests
{
    private const string TableJson = """
        { "version": 7, "categories": [
            { "id": "Video", "color": "#102030", "extensions": ["mp4", "MKV"] },
            { "id": "Documents", "color": "#AABBCC", "extensions": ["pdf"] } ] }
        """;

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void Classify_SystemAttribute_WinsOverTable()
    {
        var c = FileCategoryClassifier.FromJson(TableJson, new FakeHint(FileCategory.Images));

        Assert.AreEqual(FileCategory.System, c.Classify(FileAttributeBits.System | FileAttributeBits.Hidden, "mp4"));
        Assert.AreEqual(FileCategory.System, c.Classify(FileAttributeBits.System, "unknown"));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void Classify_Table_WinsOverHint_CaseInsensitive()
    {
        var hint = new FakeHint(FileCategory.Images);
        var c = FileCategoryClassifier.FromJson(TableJson, hint);

        Assert.AreEqual(FileCategory.Video, c.Classify(FileAttributeBits.Normal, "mp4"));
        Assert.AreEqual(FileCategory.Video, c.Classify(FileAttributeBits.Normal, "mkv"));
        Assert.AreEqual(FileCategory.Documents, c.Classify(FileAttributeBits.Hidden, "PDF"));
        Assert.AreEqual(0, hint.Calls);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void Classify_NotInTable_HintOnce_PerExtension()
    {
        var hint = new FakeHint(FileCategory.Images);
        var c = FileCategoryClassifier.FromJson(TableJson, hint);

        Assert.AreEqual(FileCategory.Images, c.Classify(FileAttributeBits.Normal, "xyz"));
        Assert.AreEqual(FileCategory.Images, c.Classify(FileAttributeBits.Normal, "XYZ"));
        Assert.AreEqual(1, hint.Calls);
        Assert.AreEqual("xyz", hint.Last);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void Classify_NoHintOrNoExtension_Other()
    {
        Assert.AreEqual(FileCategory.Other, FileCategoryClassifier.FromJson(TableJson, new FakeHint(null)).Classify(0, "xyz"));
        Assert.AreEqual(FileCategory.Other, FileCategoryClassifier.FromJson(TableJson).Classify(0, "xyz"));
        Assert.AreEqual(FileCategory.Other, FileCategoryClassifier.FromJson(TableJson, new FakeHint(FileCategory.Video)).Classify(0, string.Empty));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void FromJson_VersionAndColors()
    {
        var c = FileCategoryClassifier.FromJson(TableJson);

        Assert.AreEqual(7, c.Version);
        Assert.AreEqual(0xFF102030u, c.GetColor(FileCategory.Video));
        Assert.AreEqual(0u, c.GetColor(FileCategory.Audio));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    [DataRow("""{ "version": 1, "categories": [ { "id": "Movies", "color": "#000000", "extensions": [] } ] }""")]
    [DataRow("""{ "version": 1, "categories": [ { "id": "Video", "color": "red", "extensions": [] } ] }""")]
    [DataRow("""{ "version": 1, "categories": [ { "id": "Video", "color": "#000000", "extensions": [".mp4"] } ] }""")]
    [DataRow("""{ "version": 1, "categories": [ { "id": "Video", "color": "#000000", "extensions": ["mp4"] }, { "id": "Audio", "color": "#000000", "extensions": ["MP4"] } ] }""")]
    public void FromJson_InvalidTable_Throws(string json) =>
        Assert.ThrowsExactly<FormatException>(() => FileCategoryClassifier.FromJson(json));

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void BuiltIn_Loads_ShortCorrections_AllCategoriesHaveColors()
    {
        var c = FileCategoryClassifier.Default;

        Assert.IsLessThanOrEqualTo(30, c.Table.Count);
        Assert.AreEqual(FileCategory.Video, c.ClassifyExtension("ts"));
        Assert.AreEqual(FileCategory.Video, c.ClassifyExtension("m2ts"));
        Assert.AreEqual(FileCategory.Documents, c.ClassifyExtension("pdf"));
        Assert.AreEqual(FileCategory.Documents, c.ClassifyExtension("xlsx"));
        Assert.AreEqual(FileCategory.Documents, c.ClassifyExtension("md"));
        Assert.AreEqual(FileCategory.Programs, c.ClassifyExtension("dll"));
        Assert.AreEqual(FileCategory.Images, c.ClassifyExtension("psd"));
        Assert.AreEqual(FileCategory.Other, c.ClassifyExtension("mkv"), "not a correction: Windows decides");
        foreach (var category in Enum.GetValues<FileCategory>())
        {
            Assert.AreNotEqual(0u, c.GetColor(category), category.ToString());
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void BuiltIn_Corrections_WinOverWindowsHint_SystemAttributeWinsOverAll()
    {
        // Windows perceives "ts" as text; the correction makes it Video. Unknown extensions go to Windows.
        var hint = new FakeHint(FileCategory.Documents);
        var c = new FileCategoryClassifier(hint);

        Assert.AreEqual(FileCategory.Video, c.Classify(FileAttributeBits.Normal, "ts"));
        Assert.AreEqual(FileCategory.Documents, c.Classify(FileAttributeBits.Normal, "pdf"));
        Assert.AreEqual(0, hint.Calls);
        Assert.AreEqual(FileCategory.Documents, c.Classify(FileAttributeBits.Normal, "txt"));
        Assert.AreEqual(1, hint.Calls);
        Assert.AreEqual(FileCategory.System, c.Classify(FileAttributeBits.System, "ts"));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-03")]
    public void MapExtensions_PerTreeId_SystemAttributePerFile()
    {
        var tree = new FileTree(@"C:\");
        var movie = tree.AddChild(tree.Root, "a.mp4", NodeData.File(10, 10));
        var sys = tree.AddChild(tree.Root, "b.mp4", NodeData.File(10, 10) with { Attributes = FileAttributeBits.System });
        var none = tree.AddChild(tree.Root, "README", NodeData.File(10, 10));
        tree.Complete(attributeHardLinks: false);
        var c = FileCategoryClassifier.FromJson(TableJson);

        var map = c.MapExtensions(tree);

        Assert.AreEqual(tree.ExtensionCount, map.Length);
        Assert.AreEqual(FileCategory.Video, FileCategoryClassifier.Classify(map, tree.GetExtensionId(movie), tree.GetInfo(movie).Attributes));
        Assert.AreEqual(FileCategory.System, FileCategoryClassifier.Classify(map, tree.GetExtensionId(sys), tree.GetInfo(sys).Attributes));
        Assert.AreEqual(FileCategory.Other, FileCategoryClassifier.Classify(map, tree.GetExtensionId(none), 0));
    }

    private sealed class FakeHint(FileCategory? result) : IFileTypeHint
    {
        public int Calls { get; private set; }

        public string? Last { get; private set; }

        public FileCategory? GetCategory(string extension)
        {
            Calls++;
            Last = extension;
            return result;
        }
    }
}
