using FreeSpaceManager.Core.Paths;

namespace FreeSpaceManager.Core.Tests.Paths;

[TestClass]
public sealed class PathInputNormalizerTests
{
    private static string Expand(string s) =>
        s.Replace("%USERPROFILE%", @"C:\Users\Тест", StringComparison.OrdinalIgnoreCase)
         .Replace("%EMPTY%", string.Empty, StringComparison.OrdinalIgnoreCase);

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-03")]
    [DataRow(@"\\server\share", @"\\server\share\")]
    [DataRow(@"\\server\share\", @"\\server\share\")]
    [DataRow(@"\\server\share\dir\sub", @"\\server\share\")]
    [DataRow(@"\\Сервер\Общая папка\x", @"\\Сервер\Общая папка\")]
    [DataRow(@"D:\Work", null)]
    [DataRow(@"\\?\D:\Work", null)]
    [DataRow(@"\\server", null)]
    [DataRow(@"\\server\", null)]
    [DataRow(@"\\", null)]
    public void GetUncShareRoot(string path, string? expected) =>
        Assert.AreEqual(expected, PathInputNormalizer.GetUncShareRoot(path));

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    // Rows of the FR-SCAN-02 table
    [DataRow(@"D:\Work", @"D:\Work", false)]
    [DataRow(@"D:\Work\", @"D:\Work", false)]
    [DataRow("\"D:\\Work\"", @"D:\Work", false)]
    [DataRow("C:", @"C:\", false)]
    [DataRow("C:\"", @"C:\", false)]
    [DataRow(@"%USERPROFILE%\Downloads", @"C:\Users\Тест\Downloads", false)]
    [DataRow(@"\\server\share\dir", @"\\server\share\dir", true)]
    [DataRow(@"\\?\D:\very\long\path", @"D:\very\long\path", false)]
    // Additional
    [DataRow("\"C:\\\"", @"C:\", false)]
    [DataRow(@"C:\", @"C:\", false)]
    [DataRow(@"c:\work", @"C:\work", false)]
    [DataRow("  D:\\Work  ", @"D:\Work", false)]
    [DataRow(@"D:/Work/sub/", @"D:\Work\sub", false)]
    [DataRow(@"D:\\Work\\\sub", @"D:\Work\sub", false)]
    [DataRow(@"D:\a\.\b\..\c", @"D:\a\c", false)]
    [DataRow(@"D:\..\..\x", @"D:\x", false)]
    [DataRow(@"D:\name. \dir.", @"D:\name. \dir.", false)]
    [DataRow(@"D:\Папка 🚀", @"D:\Папка 🚀", false)]
    [DataRow(@"\\server\share", @"\\server\share", true)]
    [DataRow(@"\\server\share\", @"\\server\share", true)]
    [DataRow(@"\\server\share\a\..\b", @"\\server\share\b", true)]
    [DataRow(@"\\?\UNC\server\share\dir", @"\\server\share\dir", true)]
    [DataRow(@"\\.\D:\x", @"D:\x", false)]
    [DataRow(@"\\?\D:", @"D:\", false)]
    public void Normalize_Accepts(string input, string expected, bool isUnc)
    {
        var result = PathInputNormalizer.Normalize(input, Expand);

        Assert.IsTrue(result.IsValid, $"{input} → {result.Error}");
        Assert.AreEqual(expected, result.Path);
        Assert.AreEqual(isUnc, result.IsUnc);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    [DataRow(null, PathInputError.Empty)]
    [DataRow("", PathInputError.Empty)]
    [DataRow("  \"\" ", PathInputError.Empty)]
    [DataRow("%EMPTY%", PathInputError.Relative)]
    [DataRow(@"Work\sub", PathInputError.Relative)]
    [DataRow(@".\Work", PathInputError.Relative)]
    [DataRow(@"..\Work", PathInputError.Relative)]
    [DataRow(@"\Work", PathInputError.Relative)]
    [DataRow(@"C:Work", PathInputError.Relative)]
    [DataRow("shell:Downloads", PathInputError.ShellNamespace)]
    [DataRow("SHELL:::{645FF040-5081-101B-9F08-00AA002F954E}", PathInputError.ShellNamespace)]
    [DataRow("file:///C:/Work", PathInputError.FileUri)]
    [DataRow("FILE://server/share", PathInputError.FileUri)]
    [DataRow("http://example.com/x", PathInputError.UnsupportedScheme)]
    [DataRow(@"D:\a|b", PathInputError.InvalidCharacters)]
    [DataRow(@"D:\a?b", PathInputError.InvalidCharacters)]
    [DataRow(@"D:\a\b:stream", PathInputError.InvalidCharacters)]
    [DataRow("D:\\a\tb", PathInputError.InvalidCharacters)]
    [DataRow(@"\\server", PathInputError.Unsupported)]
    [DataRow(@"\\server\", PathInputError.Unsupported)]
    [DataRow(@"\\server\sh*re", PathInputError.InvalidCharacters)]
    [DataRow(@"\\?\Volume{12345678-1234-1234-1234-123456789012}\", PathInputError.Unsupported)]
    public void Normalize_Rejects(string? input, PathInputError expected)
    {
        var result = PathInputNormalizer.Normalize(input, Expand);

        Assert.IsFalse(result.IsValid);
        Assert.AreEqual(expected, result.Error);
        Assert.IsNull(result.Path);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    public void Normalize_LongerThan260_Accepted()
    {
        string input = @"D:\" + string.Join('\\', Enumerable.Repeat(new string('a', 100), 5));

        var result = PathInputNormalizer.Normalize(input);

        Assert.IsTrue(result.IsValid);
        Assert.IsGreaterThan(260, result.Path!.Length);
        Assert.AreEqual(input, result.Path);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-02")]
    public void Normalize_DefaultExpander_UsesEnvironment()
    {
        string? temp = Environment.GetEnvironmentVariable("TEMP");
        Assert.IsNotNull(temp);

        var result = PathInputNormalizer.Normalize("%TEMP%");

        Assert.IsTrue(result.IsValid);
        Assert.AreEqual(temp.TrimEnd('\\'), result.Path, ignoreCase: true);
    }

    [TestMethod]
    [DataRow(@"D:\Work", @"\\?\D:\Work")]
    [DataRow(@"C:\", @"\\?\C:\")]
    [DataRow(@"\\server\share\dir", @"\\?\UNC\server\share\dir")]
    [DataRow(@"\\?\D:\x", @"\\?\D:\x")]
    public void ToExtendedPath_AddsPrefix(string display, string expected)
    {
        Assert.AreEqual(expected, PathInputNormalizer.ToExtendedPath(display));
    }

    [TestMethod]
    [DataRow(@"\\?\D:\Work", @"D:\Work")]
    [DataRow(@"\\?\UNC\server\share\dir", @"\\server\share\dir")]
    [DataRow(@"D:\x", @"D:\x")]
    public void ToDisplayPath_StripsPrefix(string extended, string expected)
    {
        Assert.AreEqual(expected, PathInputNormalizer.ToDisplayPath(extended));
    }
}
