using FreeSpaceManager.Core.Shell;

namespace FreeSpaceManager.Core.Tests.Shell;

/// <summary>Reading Windows deletion reports (FR-ACT-06, ADR-017: codes from spike S2 --explorer).</summary>
[TestClass]
public sealed class DeletionTests
{
    private const int Pending = 0x0027000B;
    private const int UserIgnored = 0x00270005;
    private const int SharingViolation = unchecked((int)0x80270027);

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    [DataRow(0, true, DeleteOutcome.Recycled)]
    [DataRow(DeleteClassifier.DontProcessChildren, true, DeleteOutcome.Recycled)]
    [DataRow(DeleteClassifier.DontProcessChildren, false, DeleteOutcome.Destroyed)]
    [DataRow(0, false, DeleteOutcome.Destroyed)]
    [DataRow(Pending, false, DeleteOutcome.NotDeleted)]
    [DataRow(UserIgnored, false, DeleteOutcome.NotDeleted)]
    [DataRow(SharingViolation, false, DeleteOutcome.NotDeleted)]
    public void Classify(int hr, bool hasNewItem, DeleteOutcome expected) =>
        Assert.AreEqual(expected, DeleteClassifier.Classify(hr, hasNewItem));

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    [DataRow(DeleteOutcome.Recycled, true, DeleteOutcome.NotDeleted)]
    [DataRow(DeleteOutcome.Destroyed, true, DeleteOutcome.NotDeleted)]
    [DataRow(DeleteOutcome.Recycled, false, DeleteOutcome.Recycled)]
    [DataRow(DeleteOutcome.Destroyed, false, DeleteOutcome.Destroyed)]
    [DataRow(DeleteOutcome.NotDeleted, false, DeleteOutcome.Missing)]
    [DataRow(null, false, DeleteOutcome.Missing)]
    [DataRow(null, true, DeleteOutcome.NotDeleted)]
    public void Final_ExistenceWins(DeleteOutcome? reported, bool exists, DeleteOutcome expected) =>
        Assert.AreEqual(expected, DeleteClassifier.Final(reported, exists));

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public void Collector_LockedFileSkipped_OtherRecycled()
    {
        // Spike S2 E4: the locked file is reported twice (pending, then skipped) and stays on disk.
        var c = new DeleteReportCollector([@"C:\t\locked.txt", @"C:\t\free.txt"]);
        c.Report(0, @"C:\t\locked.txt", Pending, false);
        c.Report(1, @"C:\t\free.txt", DeleteClassifier.DontProcessChildren, true);
        c.Report(0, @"C:\t\locked.txt", UserIgnored, false);

        var result = c.Build(p => p.EndsWith("locked.txt", StringComparison.Ordinal));

        Assert.AreEqual(DeleteOutcome.NotDeleted, result.Items[0].Outcome);
        Assert.AreEqual(DeleteOutcome.Recycled, result.Items[1].Outcome);
        Assert.IsFalse(result.Unattributed);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public void Collector_PartialFolder_NestedRelativePaths()
    {
        var c = new DeleteReportCollector([@"C:\t\Dir\", @"C:\t\Other"]);
        c.Report(null, @"c:\T\dir\a.txt", 0, true);
        c.Report(null, @"C:\t\Dir\sub\b.txt", DeleteClassifier.DontProcessChildren, false);
        c.Report(null, @"C:\t\Dir\locked.txt", SharingViolation, false);
        c.Report(null, @"C:\t\DirX\c.txt", 0, true); // not inside Dir: no owner

        var result = c.Build(p => p.StartsWith(@"C:\t\Dir", StringComparison.Ordinal));

        Assert.AreEqual(DeleteOutcome.NotDeleted, result.Items[0].Outcome);
        CollectionAssert.AreEqual(new[] { "a.txt", @"sub\b.txt" }, result.Items[0].Nested.ToArray());
        Assert.AreEqual(DeleteOutcome.Missing, result.Items[1].Outcome);
        Assert.IsTrue(result.Unattributed);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-ACT-06")]
    public void Collector_FolderGone_NestedDropped()
    {
        var c = new DeleteReportCollector([@"C:\t\Dir"]);
        c.Report(null, @"C:\t\Dir\a.txt", 0, false);
        c.Report(null, null, 0, false);
        c.Report(0, @"C:\t\Dir", 0, false);

        var result = c.Build(_ => false);

        Assert.AreEqual(DeleteOutcome.Destroyed, result.Items[0].Outcome);
        Assert.IsEmpty(result.Items[0].Nested);
        Assert.IsTrue(result.Unattributed);
    }
}
