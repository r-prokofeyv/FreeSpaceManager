using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Shell;

using A = FreeSpaceManager.Core.Model.FileAttributeBits;

namespace FreeSpaceManager.Core.Tests.Shell;

/// <summary>Grouping of "Show in File Explorer" by folder (FR-ACT-02).</summary>
[TestClass]
public sealed class ExplorerSelectionTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    public void SingleFile_OneGroupWithParent()
    {
        var groups = ExplorerSelection.Group([@"C:\Work\a.txt"]);

        Assert.HasCount(1, groups);
        Assert.AreEqual(@"C:\Work", groups[0].Folder);
        CollectionAssert.AreEqual(new[] { @"C:\Work\a.txt" }, groups[0].Items.ToArray());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    public void SameParent_OneGroupInInputOrder()
    {
        var groups = ExplorerSelection.Group([@"C:\Work\b", @"C:\Work\a.txt", @"C:\Work\c\"]);

        Assert.HasCount(1, groups);
        CollectionAssert.AreEqual(new[] { @"C:\Work\b", @"C:\Work\a.txt", @"C:\Work\c\" }, groups[0].Items.ToArray());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    [DataRow(5)]
    [DataRow(6)]
    public void DifferentParents_OneGroupEach(int parents)
    {
        var paths = Enumerable.Range(0, parents).Select(i => $@"D:\p{i}\f.bin");

        var groups = ExplorerSelection.Group(paths);

        Assert.HasCount(parents, groups);
        Assert.AreEqual(@"D:\p0", groups[0].Folder);
        Assert.AreEqual(@$"D:\p{parents - 1}", groups[^1].Folder);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    public void ParentsDifferingInCase_Grouped()
    {
        // Another folder in between: the case-insensitive match joins non-adjacent paths.
        var groups = ExplorerSelection.Group([@"C:\Work\a", @"D:\x", @"c:\work\b"]);

        Assert.HasCount(2, groups);
        Assert.AreEqual(@"C:\Work", groups[0].Folder, "the first spelling of the folder is kept");
        CollectionAssert.AreEqual(new[] { @"C:\Work\a", @"c:\work\b" }, groups[0].Items.ToArray(), "paths keep their own spelling");
        Assert.AreEqual(@"D:\", groups[1].Folder);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    [DataRow(@"C:\")]
    [DataRow(@"\\srv\share")]
    [DataRow(@"\\srv\share\")]
    public void VolumeOrShareRoot_OwnGroupWithoutFolder(string root)
    {
        var groups = ExplorerSelection.Group([root, @"C:\x.txt"]);

        Assert.HasCount(2, groups);
        Assert.IsNull(groups[0].Folder);
        CollectionAssert.AreEqual(new[] { root }, groups[0].Items.ToArray());
        Assert.AreEqual(@"C:\", groups[1].Folder);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    public void UncChild_GroupedByShareFolder()
    {
        var groups = ExplorerSelection.Group([@"\\srv\share\a", @"\\srv\share\b"]);

        Assert.HasCount(1, groups);
        Assert.AreEqual(@"\\srv\share", groups[0].Folder);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    public void EmptyAndDuplicates_Ignored()
    {
        Assert.IsEmpty(ExplorerSelection.Group([]));

        var groups = ExplorerSelection.Group([@"C:\a\f", "", @"C:\A\F"]);

        Assert.HasCount(1, groups);
        Assert.HasCount(1, groups[0].Items);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-02")]
    public void ConfirmationThreshold_IsFive() => Assert.AreEqual(5, ExplorerSelection.MaxWindowsWithoutConfirmation);
}

/// <summary>"Open": warning only for non-downloaded cloud files (FR-ACT-01, ADR-018).</summary>
[TestClass]
public sealed class OpenPolicyTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    [DataRow(A.Archive | A.RecallOnDataAccess, NodeTraits.Cloud, true)]
    [DataRow(A.Archive | A.RecallOnOpen, NodeTraits.Cloud, true)]
    [DataRow(A.Archive | A.Offline, NodeTraits.None, true)]
    [DataRow(A.Archive | A.Pinned, NodeTraits.Cloud, false)] // downloaded and pinned
    [DataRow(A.Archive, NodeTraits.Cloud, false)] // downloaded
    [DataRow(A.Archive, NodeTraits.None, false)] // regular file, including .exe: Windows decides
    [DataRow(A.Directory | A.RecallOnDataAccess, NodeTraits.Directory | NodeTraits.CloudNotLoaded, false)]
    [DataRow(A.Directory, NodeTraits.Directory, false)]
    public void RequiresCloudDownload(uint attributes, NodeTraits flags, bool expected)
    {
        var info = new NodeInfo(new NodeId(1, 0), NodeId.None, 100, 0, 0, 0, attributes, 0, 0, UInt128.Zero, flags);

        Assert.AreEqual(expected, OpenPolicy.RequiresCloudDownload(info));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-01")]
    public void ShellOutcome_CancelledIsNotError()
    {
        Assert.IsFalse(ShellOutcome.Success.IsError);
        Assert.IsFalse(ShellOutcome.Failure(ShellOutcome.ErrorCancelled).IsError);
        Assert.IsTrue(ShellOutcome.Failure(2).IsError);
    }
}
