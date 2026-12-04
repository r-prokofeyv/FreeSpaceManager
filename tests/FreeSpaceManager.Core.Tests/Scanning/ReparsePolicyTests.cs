using FreeSpaceManager.Core.Model;
using FreeSpaceManager.Core.Scanning;

using A = FreeSpaceManager.Core.Model.FileAttributeBits;
using T = FreeSpaceManager.Core.Scanning.ReparseTags;

namespace FreeSpaceManager.Core.Tests.Scanning;

/// <summary>ARC-06 "tag → behavior" table on synthetic data (FR-SCAN-06 AC2, FR-SCAN-07).</summary>
[TestClass]
public sealed class ReparsePolicyTests
{
    private const uint Dir = A.Directory;
    private const uint DirReparse = A.Directory | A.ReparsePoint;
    private const uint FileReparse = A.Archive | A.ReparsePoint;

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-06")]
    // Directory: name surrogates, do not traverse
    [DataRow(DirReparse, T.MountPoint, true, false, EntryDisposition.LinkNotFollowed)]
    [DataRow(DirReparse, T.Symlink, true, false, EntryDisposition.LinkNotFollowed)]
    [DataRow(DirReparse, T.LxSymlink, true, false, EntryDisposition.LinkNotFollowed)]
    [DataRow(DirReparse, 0xA0000099u, true, false, EntryDisposition.LinkNotFollowed)] // unknown surrogate
    // Directory: cloud tags, traverse
    [DataRow(DirReparse, T.Cloud, true, false, EntryDisposition.Traverse)]
    [DataRow(DirReparse, T.Cloud3, true, false, EntryDisposition.Traverse)]
    [DataRow(DirReparse, 0x9000F01Au, true, false, EntryDisposition.Traverse)]
    [DataRow(DirReparse | A.RecallOnDataAccess, T.Cloud3, true, false, EntryDisposition.Traverse)]
    // Directory: non-downloaded cloud one with the "do not expand" setting
    [DataRow(DirReparse | A.RecallOnDataAccess, T.Cloud3, true, true, EntryDisposition.CloudNotLoaded)]
    [DataRow(DirReparse | A.Pinned, T.Cloud3, true, true, EntryDisposition.Traverse)]
    // Directory: other non-surrogate tags, traverse
    [DataRow(DirReparse, T.Wci, true, false, EntryDisposition.Traverse)]
    [DataRow(DirReparse, T.Projfs, true, false, EntryDisposition.Traverse)]
    [DataRow(DirReparse, T.Dedup, true, false, EntryDisposition.Traverse)]
    // Directory: regular
    [DataRow(Dir, 0u, true, false, EntryDisposition.Traverse)]
    [DataRow(Dir, 0u, false, false, EntryDisposition.Traverse)]
    // Fallback without a tag (FileIdBothDirectoryInfo): a reparse directory is not traversed
    [DataRow(DirReparse, 0u, false, false, EntryDisposition.LinkNotFollowed)]
    // File: any tag is a leaf
    [DataRow(FileReparse, T.Wof, true, false, EntryDisposition.FileLeaf)]
    [DataRow(FileReparse, T.Dedup, true, false, EntryDisposition.FileLeaf)]
    [DataRow(FileReparse, T.Cloud3, true, false, EntryDisposition.FileLeaf)]
    [DataRow(FileReparse, T.Symlink, true, false, EntryDisposition.FileLeaf)]
    [DataRow(FileReparse, T.AppExecLink, true, false, EntryDisposition.FileLeaf)]
    [DataRow(FileReparse, T.LxSymlink, true, false, EntryDisposition.FileLeaf)]
    [DataRow(FileReparse, T.AfUnix, true, false, EntryDisposition.FileLeaf)]
    [DataRow(A.Archive, 0u, true, false, EntryDisposition.FileLeaf)]
    [DataRow(A.Archive | A.RecallOnDataAccess, T.Cloud3, true, true, EntryDisposition.FileLeaf)]
    public void Classify_FollowsTagTable(uint attributes, uint tag, bool tagKnown, bool doNotExpand, EntryDisposition expected)
    {
        Assert.AreEqual(expected, ReparsePolicy.Classify(attributes, tag, tagKnown, doNotExpand));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-07")]
    [DataRow(A.Archive, true)]
    [DataRow(A.Archive | A.SparseFile | A.Compressed, true)]
    [DataRow(A.Archive | A.RecallOnDataAccess, false)]
    [DataRow(A.Archive | A.RecallOnOpen, false)]
    [DataRow(A.Archive | A.Offline, false)]
    [DataRow(FileReparse, false)]
    [DataRow(Dir, false)]
    public void MayQueryLinkCount_OnlyRegularLocalFiles(uint attributes, bool expected)
    {
        Assert.AreEqual(expected, ReparsePolicy.MayQueryLinkCount(attributes));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-04")]
    [DataRow(A.Archive, 1_000_000L, 0L, true)] // WOF: wof.sys hides the reparse point, AllocationSize = 0
    [DataRow(A.Archive, 1_000_000L, 4096L, false)]
    [DataRow(A.Archive, 1024L, 0L, false)] // may be resident
    [DataRow(A.Archive, 1025L, 0L, true)]
    [DataRow(A.Archive, 0L, 0L, false)]
    [DataRow(A.Archive | A.SparseFile, 1_000_000L, 0L, false)] // sparse without data: a legitimate 0
    [DataRow(A.Archive | A.Compressed, 1_000_000L, 0L, true)]
    [DataRow(FileReparse, 1_000_000L, 0L, false)]
    [DataRow(A.Archive | A.RecallOnDataAccess, 1_000_000L, 0L, false)] // cloud files are not opened
    [DataRow(A.Archive | A.Offline, 1_000_000L, 0L, false)]
    [DataRow(Dir, 1_000_000L, 0L, false)]
    public void NeedsAllocationProbe_OnlySuspiciousRegularFiles(uint attributes, long logical, long allocated, bool expected)
    {
        Assert.AreEqual(expected, ReparsePolicy.NeedsAllocationProbe(attributes, logical, allocated));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-07")]
    [DataRow(FileReparse, T.Cloud, true)]
    [DataRow(FileReparse, T.Cloud3, true)]
    [DataRow(A.Archive | A.Offline, 0u, true)]
    [DataRow(A.Archive | A.RecallOnOpen, 0u, true)]
    [DataRow(FileReparse, T.Wof, false)]
    [DataRow(A.Archive, T.Cloud3, false)] // a tag without the reparse attribute does not count
    public void IsCloud(uint attributes, uint tag, bool expected)
    {
        Assert.AreEqual(expected, ReparsePolicy.IsCloud(attributes, tag));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-06")]
    public void TraitsFor_MapsDispositionAndAttributes()
    {
        Assert.AreEqual(
            NodeTraits.Directory | NodeTraits.Reparse | NodeTraits.LinkNotFollowed,
            ReparsePolicy.TraitsFor(DirReparse, T.MountPoint, EntryDisposition.LinkNotFollowed));
        Assert.AreEqual(
            NodeTraits.Directory | NodeTraits.Reparse | NodeTraits.Cloud | NodeTraits.CloudNotLoaded,
            ReparsePolicy.TraitsFor(DirReparse | A.RecallOnDataAccess, T.Cloud3, EntryDisposition.CloudNotLoaded));
        Assert.AreEqual(
            NodeTraits.Reparse | NodeTraits.Cloud,
            ReparsePolicy.TraitsFor(FileReparse | A.RecallOnDataAccess, T.Cloud3, EntryDisposition.FileLeaf));
        Assert.AreEqual(NodeTraits.None, ReparsePolicy.TraitsFor(A.Archive, 0, EntryDisposition.FileLeaf));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-04")]
    [DataRow(StorageKind.Ssd, 16, 16)]
    [DataRow(StorageKind.Ssd, 32, 16)]
    [DataRow(StorageKind.Unknown, 4, 4)]
    [DataRow(StorageKind.Removable, 8, 8)]
    [DataRow(StorageKind.Hdd, 16, 2)]
    [DataRow(StorageKind.Network, 16, 8)]
    public void Parallelism_ByStorageKind(StorageKind kind, int processors, int expected)
    {
        Assert.AreEqual(expected, ScanParallelism.For(kind, processors));
    }
}
