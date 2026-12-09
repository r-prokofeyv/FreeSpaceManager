using FreeSpaceManager.Presentation.ViewModels;

namespace FreeSpaceManager.Presentation.Tests;

[TestClass]
public sealed class PathCrumbsTests
{
    [TestMethod]
    [TestProperty("Requirement", "UX-02")]
    [DataRow(@"C:\", @"C:=C:\", "C:")]
    [DataRow(@"C:\Users\me", @"C:=C:\|Users=C:\Users|me=C:\Users\me", "me")]
    [DataRow(@"\\nas\media", @"\\nas\media=\\nas\media", "media")]
    [DataRow(@"\\nas\media\films", @"\\nas\media=\\nas\media|films=\\nas\media\films", "films")]
    [DataRow(@"\\?\Volume{1}\a", @"\\?\Volume{1}\a=\\?\Volume{1}\a", @"\\?\Volume{1}\a")]
    public void Split_FoldersFromTheDriveOrShare(string path, string expected, string name)
    {
        Assert.AreEqual(expected, string.Join('|', PathCrumbs.Split(path).Select(c => $"{c.Name}={c.Path}")));
        Assert.AreEqual(name, PathCrumbs.NameOf(path));
    }
}
