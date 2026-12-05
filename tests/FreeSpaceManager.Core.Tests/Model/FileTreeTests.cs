using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Model;

[TestClass]
public sealed class FileTreeTests
{
    private static FileTree BuildSample(out NodeId docs, out NodeId big, out NodeId empty)
    {
        // C:\
        // ├─ Docs\ (a.txt 100/4096, B.TXT 50/4096, sub\ (c.bin 1000/8192))
        // ├─ big.iso 10000/12288
        // └─ Empty\
        var tree = new FileTree(@"C:\");
        docs = tree.AddChild(tree.Root, "Docs", NodeData.Directory());
        tree.AddChild(docs, "a.txt", NodeData.File(100, 4096));
        tree.AddChild(docs, "B.TXT", NodeData.File(50, 4096));
        var sub = tree.AddChild(docs, "sub", NodeData.Directory());
        tree.AddChild(sub, "c.bin", NodeData.File(1000, 8192));
        big = tree.AddChild(tree.Root, "big.iso", NodeData.File(10000, 12288));
        empty = tree.AddChild(tree.Root, "Empty", NodeData.Directory());
        tree.Complete(attributeHardLinks: false);
        return tree;
    }

    private static List<string> ChildNames(FileTree tree, NodeId id)
    {
        var names = new List<string>();
        foreach (var child in tree.GetChildren(id))
        {
            names.Add(tree.GetName(child).ToString());
        }

        return names;
    }

    private static void AssertChildren(FileTree tree, NodeId id, params string[] expected) =>
        Assert.AreEqual(string.Join("|", expected), string.Join("|", ChildNames(tree, id)));

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-04")]
    public void Complete_AggregatesSizesAndCounts()
    {
        var tree = BuildSample(out var docs, out _, out var empty);

        var root = tree.GetInfo(tree.Root);
        Assert.AreEqual(11150, root.Logical);
        Assert.AreEqual(28672, root.Allocated);
        Assert.AreEqual(4, root.FileCount);
        Assert.AreEqual(3, root.DirCount);

        var d = tree.GetInfo(docs);
        Assert.AreEqual(1150, d.Logical);
        Assert.AreEqual(16384, d.Allocated);
        Assert.AreEqual(3, d.FileCount);
        Assert.AreEqual(1, d.DirCount);

        var e = tree.GetInfo(empty);
        Assert.AreEqual(0, e.Allocated);
        Assert.AreEqual(0, e.FileCount);
        Assert.IsTrue(e.IsDirectory);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-08")]
    public void Complete_SortsChildrenBySizeDescending_ThenByName()
    {
        var tree = BuildSample(out var docs, out _, out _);

        AssertChildren(tree, tree.Root, "Docs", "big.iso", "Empty");
        AssertChildren(tree, docs, "sub", "a.txt", "B.TXT");
        Assert.AreEqual(SizeMode.Allocated, tree.SortMode);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-08")]
    public void SortChildren_Logical_ReordersWithoutRescan()
    {
        var tree = BuildSample(out var docs, out _, out _);
        long version = tree.ModelVersion;

        tree.SortChildren(SizeMode.Logical);

        AssertChildren(tree, tree.Root, "big.iso", "Docs", "Empty");
        AssertChildren(tree, docs, "sub", "a.txt", "B.TXT");
        Assert.IsGreaterThan(version, tree.ModelVersion);
    }

    [TestMethod]
    public void Sort_EqualSizes_OrdersByNameCaseInsensitive()
    {
        var tree = new FileTree(@"D:\");
        tree.AddChild(tree.Root, "b", NodeData.File(1, 1));
        tree.AddChild(tree.Root, "A", NodeData.File(1, 1));
        tree.AddChild(tree.Root, "a", NodeData.File(1, 1));
        tree.AddChild(tree.Root, "C", NodeData.File(1, 1));
        tree.Complete(false);

        AssertChildren(tree, tree.Root, "A", "a", "b", "C");
    }

    [TestMethod]
    [DataRow(@"C:\", @"C:\Docs\sub\c.bin")]
    [DataRow(@"D:\Work", @"D:\Work\Docs\sub\c.bin")]
    [DataRow(@"\\server\share", @"\\server\share\Docs\sub\c.bin")]
    [DataRow(@"\\server\share\", @"\\server\share\Docs\sub\c.bin")]
    public void GetFullPath_JoinsNamesWithSingleSeparator(string root, string expected)
    {
        var tree = new FileTree(root);
        var docs = tree.AddChild(tree.Root, "Docs", NodeData.Directory());
        var sub = tree.AddChild(docs, "sub", NodeData.Directory());
        var file = tree.AddChild(sub, "c.bin", NodeData.File(1, 1));

        Assert.AreEqual(expected, tree.GetFullPath(file));
        Assert.AreEqual(root, tree.GetFullPath(tree.Root));
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-REL-01")]
    public void Names_UnicodeAndLongPaths_RoundTrip()
    {
        var tree = new FileTree(@"C:\t");
        string emoji = "Папка 🚀 ü";
        string longName = new('x', 255);
        var a = tree.AddChild(tree.Root, emoji, NodeData.Directory());
        var current = a;
        for (int i = 0; i < 5; i++)
        {
            current = tree.AddChild(current, longName, NodeData.Directory());
        }

        string path = tree.GetFullPath(current);
        Assert.IsGreaterThan(260, path.Length);
        Assert.AreEqual(@"C:\t\" + emoji + string.Concat(Enumerable.Repeat(@"\" + longName, 5)), path);
        Assert.AreEqual(emoji, tree.GetName(a).ToString());
    }

    [TestMethod]
    public void ManyNodes_CrossChunkBoundaries()
    {
        var tree = new FileTree(@"C:\");
        var ids = new List<NodeId>();
        var dir = tree.Root;
        for (int i = 0; i < 20_000; i++)
        {
            if (i % 1000 == 0)
            {
                dir = tree.AddChild(tree.Root, $"dir{i:D5}" + new string('d', 200), NodeData.Directory());
            }

            ids.Add(tree.AddChild(dir, $"f{i:D5}.dat" + new string('n', 100), NodeData.File(i, i)));
        }

        tree.Complete(false);

        Assert.AreEqual(20_000, tree.GetInfo(tree.Root).FileCount);
        Assert.AreEqual(20_000L * 19_999 / 2, tree.GetInfo(tree.Root).Logical);
        for (int i = 0; i < ids.Count; i += 997)
        {
            Assert.StartsWith($"f{i:D5}.dat", tree.GetName(ids[i]).ToString());
            Assert.AreEqual(i, tree.GetInfo(ids[i]).Logical);
        }

        Assert.AreEqual(20_000L * (10 + 100) + (20 * 208) + 3, tree.NameChars);
    }

    [TestMethod]
    public void Extensions_CaseInsensitive_LowerCased()
    {
        var tree = new FileTree(@"C:\");
        var a = tree.AddChild(tree.Root, "A.JPG", NodeData.File(1, 1));
        var b = tree.AddChild(tree.Root, "b.jpg", NodeData.File(1, 1));
        var none = tree.AddChild(tree.Root, "README", NodeData.File(1, 1));
        var trailing = tree.AddChild(tree.Root, "name.", NodeData.File(1, 1));
        var dotfile = tree.AddChild(tree.Root, ".gitignore", NodeData.File(1, 1));
        var tooLong = tree.AddChild(tree.Root, "x." + new string('e', 17), NodeData.File(1, 1));
        var dir = tree.AddChild(tree.Root, "folder.d", NodeData.Directory());

        Assert.AreEqual("jpg", tree.GetExtension(a));
        Assert.AreEqual("jpg", tree.GetExtension(b));
        Assert.AreEqual(string.Empty, tree.GetExtension(none));
        Assert.AreEqual(string.Empty, tree.GetExtension(trailing));
        Assert.AreEqual("gitignore", tree.GetExtension(dotfile));
        Assert.AreEqual(string.Empty, tree.GetExtension(tooLong));
        Assert.AreEqual(string.Empty, tree.GetExtension(dir));
    }

    [TestMethod]
    public void AddChild_InvalidInput_Throws()
    {
        var tree = new FileTree(@"C:\");
        var file = tree.AddChild(tree.Root, "f", NodeData.File(1, 1));

        Assert.ThrowsExactly<InvalidOperationException>(() => tree.AddChild(file, "x", NodeData.File(1, 1)));
        Assert.ThrowsExactly<ArgumentException>(() => tree.AddChild(tree.Root, string.Empty, NodeData.File(1, 1)));
        Assert.ThrowsExactly<ArgumentException>(() => tree.AddChild(new NodeId(99, 0), "x", NodeData.File(1, 1)));
        Assert.ThrowsExactly<ArgumentException>(() => tree.GetInfo(NodeId.None));
        Assert.ThrowsExactly<ArgumentException>(() => new FileTree(string.Empty));
    }

    [TestMethod]
    public void Directory_OwnSizeIsIgnored()
    {
        var tree = new FileTree(@"C:\");
        var dir = tree.AddChild(tree.Root, "d", new NodeData(999, 4096, FileAttributeBits.Directory, 0, 0, 7, NodeTraits.Directory));
        tree.AddChild(dir, "f", NodeData.File(10, 4096));
        tree.Complete(false);

        Assert.AreEqual(10, tree.GetInfo(dir).Logical);
        Assert.AreEqual(4096, tree.GetInfo(dir).Allocated);
        Assert.AreEqual((UInt128)7, tree.GetInfo(dir).FileId);
    }

    [TestMethod]
    public void AddFlags_MarksIncomplete_ButNotRemoved()
    {
        var tree = new FileTree(@"C:\");
        var dir = tree.AddChild(tree.Root, "d", NodeData.Directory());

        tree.AddFlags(dir, NodeTraits.Incomplete | NodeTraits.Removed);

        var info = tree.GetInfo(dir);
        Assert.IsTrue((info.Flags & NodeTraits.Incomplete) != 0);
        Assert.IsTrue(tree.IsValid(dir));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public void RemoveSubtree_SubtractsFromAncestors_AndInvalidatesIds()
    {
        var tree = BuildSample(out var docs, out _, out _);
        var sub = tree.GetChildren(docs).GetEnumerator();
        sub.MoveNext();
        var subId = sub.Current;
        var file = tree.GetChildren(subId).GetEnumerator();
        file.MoveNext();
        var fileId = file.Current;
        long version = tree.ModelVersion;

        tree.RemoveSubtree(subId);

        Assert.IsFalse(tree.IsValid(subId));
        Assert.IsFalse(tree.IsValid(fileId));
        Assert.AreEqual(NodeId.None, tree.GetIdAt(subId.Index));
        Assert.AreEqual(150, tree.GetInfo(docs).Logical);
        Assert.AreEqual(2, tree.GetInfo(docs).FileCount);
        Assert.AreEqual(0, tree.GetInfo(docs).DirCount);
        var root = tree.GetInfo(tree.Root);
        Assert.AreEqual(10150, root.Logical);
        Assert.AreEqual(20480, root.Allocated);
        Assert.AreEqual(3, root.FileCount);
        Assert.AreEqual(2, root.DirCount);
        Assert.IsGreaterThan(version, tree.ModelVersion);
        AssertChildren(tree, docs, "a.txt", "B.TXT");
        Assert.ThrowsExactly<ArgumentException>(() => tree.RemoveSubtree(subId));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public void RemoveSubtree_MiddleAndLastSibling()
    {
        var tree = BuildSample(out _, out var big, out var empty);

        tree.RemoveSubtree(big);
        tree.RemoveSubtree(empty);

        AssertChildren(tree, tree.Root, "Docs");
        Assert.AreEqual(1150, tree.GetInfo(tree.Root).Logical);
        Assert.AreEqual(2, tree.GetInfo(tree.Root).DirCount); // Docs and Docssub
    }

    [TestMethod]
    public void RemoveSubtree_Root_Throws()
    {
        var tree = BuildSample(out _, out _, out _);
        Assert.ThrowsExactly<InvalidOperationException>(() => tree.RemoveSubtree(tree.Root));
    }

    [TestMethod]
    public void GetParentAndChildCount()
    {
        var tree = BuildSample(out var docs, out _, out _);

        Assert.AreEqual(tree.Root, tree.GetParent(docs));
        Assert.AreEqual(NodeId.None, tree.GetParent(tree.Root));
        Assert.AreEqual(3, tree.GetChildCount(tree.Root));
        Assert.AreEqual(tree.Root, tree.GetInfo(docs).Parent);
        Assert.AreEqual(NodeId.None, tree.GetInfo(tree.Root).Parent);
        Assert.AreEqual(docs, tree.GetIdAt(docs.Index));
        Assert.AreEqual("None", NodeId.None.ToString());
        Assert.AreEqual($"#{docs.Index}.0", docs.ToString());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-11")]
    public void ReplaceSubtree_KeepsTargetId_UpdatesAncestors_LeavesRestUntouched()
    {
        var tree = BuildSample(out var docs, out var big, out _);
        var oldChildren = new List<NodeId>();
        foreach (var c in tree.GetChildren(docs))
        {
            oldChildren.Add(c);
        }

        var rescan = new FileTree(@"C:\Docs");
        var nested = rescan.AddChild(rescan.Root, "new", NodeData.Directory());
        rescan.AddChild(nested, "n1.dat", NodeData.File(500, 4096));
        rescan.AddChild(rescan.Root, "a.txt", NodeData.File(300, 4096));
        rescan.AddFlags(rescan.Root, NodeTraits.Incomplete);
        rescan.Complete(false);
        long version = tree.ModelVersion;

        tree.ReplaceSubtree(docs, rescan);

        Assert.IsTrue(tree.IsValid(docs));
        Assert.IsTrue(tree.IsValid(big));
        Assert.IsTrue(oldChildren.TrueForAll(c => !tree.IsValid(c)));
        var d = tree.GetInfo(docs);
        Assert.AreEqual(800, d.Logical);
        Assert.AreEqual(8192, d.Allocated);
        Assert.AreEqual(2, d.FileCount);
        Assert.AreEqual(1, d.DirCount);
        Assert.IsTrue((d.Flags & NodeTraits.Incomplete) != 0);
        var root = tree.GetInfo(tree.Root);
        Assert.AreEqual(10800, root.Logical);
        Assert.AreEqual(20480, root.Allocated);
        Assert.AreEqual(3, root.FileCount);
        Assert.AreEqual(3, root.DirCount);
        AssertChildren(tree, docs, "a.txt", "new");
        AssertChildren(tree, tree.FindDescendant(docs, "new"), "n1.dat");
        Assert.AreEqual(@"C:\Docs\new", tree.GetFullPath(tree.GetChildren(docs).GetEnumerator() is var e && e.MoveNext() && e.MoveNext() ? e.Current : NodeId.None));
        Assert.IsGreaterThan(version, tree.ModelVersion);
    }

    [TestMethod]
    public void ReplaceSubtree_InvalidArguments_Throw()
    {
        var tree = BuildSample(out var docs, out var big, out _);
        var other = new FileTree(@"C:\Docs");
        other.Complete(true);

        Assert.ThrowsExactly<ArgumentException>(() => tree.ReplaceSubtree(docs, tree));
        Assert.ThrowsExactly<InvalidOperationException>(() => tree.ReplaceSubtree(big, other));
        Assert.ThrowsExactly<ArgumentException>(() => tree.ReplaceSubtree(docs, other));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public void SetUnaccounted_AddsVirtualAllocatedOnly()
    {
        var tree = BuildSample(out _, out _, out _);
        var before = tree.GetInfo(tree.Root);

        var v = tree.SetUnaccounted(100_000);

        var root = tree.GetInfo(tree.Root);
        Assert.AreEqual(before.Allocated + 100_000, root.Allocated);
        Assert.AreEqual(before.Logical, root.Logical);
        Assert.AreEqual(before.FileCount, root.FileCount);
        Assert.AreEqual(v, tree.UnaccountedNode);
        Assert.IsTrue((tree.GetInfo(v).Flags & NodeTraits.Virtual) != 0);
        Assert.AreEqual(v, tree.GetChildren(tree.Root).GetEnumerator() is var e && e.MoveNext() ? e.Current : NodeId.None);

        var v2 = tree.SetUnaccounted(5);
        Assert.IsFalse(tree.IsValid(v));
        Assert.AreEqual(before.Allocated + 5, tree.GetInfo(tree.Root).Allocated);

        var none = tree.SetUnaccounted(0);
        Assert.AreEqual(NodeId.None, none);
        Assert.IsFalse(tree.IsValid(v2));
        Assert.AreEqual(NodeId.None, tree.UnaccountedNode);
        Assert.AreEqual(before.Allocated, tree.GetInfo(tree.Root).Allocated);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public void SetUnaccounted_RemovedViaRemoveSubtree()
    {
        var tree = BuildSample(out _, out _, out _);
        var v = tree.SetUnaccounted(1000);
        long allocated = tree.GetInfo(tree.Root).Allocated;

        tree.RemoveSubtree(v);

        Assert.AreEqual(NodeId.None, tree.UnaccountedNode);
        Assert.AreEqual(allocated - 1000, tree.GetInfo(tree.Root).Allocated);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public void SetUnaccounted_SortedBySize_FileCountUntouched_VersionGrows()
    {
        var tree = BuildSample(out _, out _, out _);
        int files = tree.GetInfo(tree.Root).FileCount;
        long version = tree.ModelVersion;

        tree.SetUnaccounted(5000);

        // Docs 16384, big.iso 12288, "?" 5000, Empty 0.
        AssertChildren(tree, tree.Root, "Docs", "big.iso", "?", "Empty");
        Assert.IsGreaterThan(version, tree.ModelVersion);

        version = tree.ModelVersion;
        tree.SetUnaccounted(0);

        Assert.AreEqual(files, tree.GetInfo(tree.Root).FileCount);
        Assert.IsGreaterThan(version, tree.ModelVersion);
    }
}
