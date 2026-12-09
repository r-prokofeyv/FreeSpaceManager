using FreeSpaceManager.Core.Shell;

namespace FreeSpaceManager.Core.Tests.Shell;

[TestClass]
public sealed class CommandLineQuotingTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-INT-02")]
    [DataRow(@"C:\Users\Me\Folder", "\"C:\\Users\\Me\\Folder\"")]
    [DataRow(@"D:\Folder With Spaces", "\"D:\\Folder With Spaces\"")]
    public void Quote_PlainPath_IsWrappedInQuotes(string path, string expected) =>
        Assert.AreEqual(expected, CommandLineQuoting.Quote(path));

    [TestMethod]
    [TestProperty("Requirement", "FR-INT-02")]
    public void Quote_DriveRoot_DoublesTheTrailingBackslash() =>
        Assert.AreEqual("\"C:\\\\\"", CommandLineQuoting.Quote(@"C:\"));

    [TestMethod]
    [TestProperty("Requirement", "FR-INT-02")]
    public void Quote_EmptyPath_Throws() =>
        Assert.ThrowsExactly<ArgumentException>(() => CommandLineQuoting.Quote(string.Empty));
}
