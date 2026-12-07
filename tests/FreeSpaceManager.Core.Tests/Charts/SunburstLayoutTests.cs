using FreeSpaceManager.Core.Charts;
using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Tests.Charts;

[TestClass]
public sealed class SunburstLayoutTests
{
    private const double Tolerance = 1e-6;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-02")]
    public void ZeroSizedFocus_HasNoRings()
    {
        var tree = new FileTree(@"C:\z");
        tree.AddChild(tree.Root, "empty", NodeData.Directory());
        tree.AddChild(tree.Root, "zero.txt", NodeData.File(0, 0));
        tree.Complete(false);

        var layout = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        Assert.IsTrue(layout.IsEmpty);
        Assert.AreEqual(0, layout.FocusSize);
        Assert.AreEqual(0, layout.RingCount);
        Assert.AreEqual(tree.Root, layout.Focus);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-02")]
    public void EmptyFoldersAndZeroByteFiles_AreNotDrawn()
    {
        var tree = new FileTree(@"C:\z");
        tree.AddChild(tree.Root, "empty", NodeData.Directory());
        tree.AddChild(tree.Root, "zero.txt", NodeData.File(0, 0));
        var data = tree.AddChild(tree.Root, "data.bin", NodeData.File(10, 4096));
        tree.Complete(false);

        var layout = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(1, layout.Count);
        Assert.AreEqual(data, layout[0].Node);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-02")]
    public void SingleChild_IsFullRing()
    {
        var tree = new FileTree(@"C:\z");
        var only = tree.AddChild(tree.Root, "only", NodeData.Directory());
        tree.AddChild(only, "a.bin", NodeData.File(10, 4096));
        tree.Complete(false);

        var layout = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(2, layout.RingCount);
        Assert.AreEqual(0, layout[0].StartAngle, Tolerance);
        Assert.AreEqual(360, layout[0].Sweep, Tolerance);
        Assert.IsTrue(layout[0].IsFullCircle);
        Assert.IsTrue(layout[1].IsFullCircle);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-02")]
    [TestProperty("Requirement", "FR-VIZ-02")]
    public void FolderOfOnlySmallItems_IsOneAggregateRing()
    {
        var tree = new FileTree(@"C:\z");
        for (int i = 0; i < 400; i++)
        {
            tree.AddChild(tree.Root, $"s{i}", NodeData.File(1, 4096));
        }

        tree.Complete(false);

        var layout = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(1, layout.Count);
        var aggregate = layout[0];
        Assert.AreEqual(SegmentKind.SmallItems, aggregate.Kind);
        Assert.AreEqual(400, aggregate.ItemCount);
        Assert.AreEqual(400 * 4096L, aggregate.Size);
        Assert.IsTrue(aggregate.IsFullCircle);
        Assert.IsTrue(aggregate.Node.IsNone);
        Assert.AreEqual(tree.Root, aggregate.Parent);
        Assert.IsNull(aggregate.Name);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-02")]
    public void HundredThousandSmallFiles_AreOneAggregateNextToLargeOnes()
    {
        var tree = new FileTree(@"C:\z");
        var big = tree.AddChild(tree.Root, "big.iso", NodeData.File(0, 100_000L * 4096));
        for (int i = 0; i < 100_000; i++)
        {
            tree.AddChild(tree.Root, $"f{i}.txt", NodeData.File(10, 4096));
        }

        tree.Complete(false);

        var layout = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(2, layout.Count);
        Assert.AreEqual(big, layout[0].Node);
        Assert.AreEqual(180, layout[0].Sweep, Tolerance);
        Assert.AreEqual(SegmentKind.SmallItems, layout[1].Kind);
        Assert.AreEqual(100_000, layout[1].ItemCount);
        Assert.AreEqual(180, layout[1].StartAngle, Tolerance);
        Assert.AreEqual(360, layout[1].EndAngle, Tolerance);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-02")]
    public void SingleSmallChild_KeepsItsOwnSegment()
    {
        var tree = new FileTree(@"C:\z");
        tree.AddChild(tree.Root, "big", NodeData.File(0, 1000));
        var small = tree.AddChild(tree.Root, "small", NodeData.File(0, 1));
        tree.Complete(false);

        var layout = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(2, layout.Count);
        Assert.AreEqual(small, layout[1].Node);
        Assert.AreEqual(SegmentKind.File, layout[1].Kind);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-02")]
    public void MinAngle_FromOptions_DecidesWhatIsSmall()
    {
        var tree = new FileTree(@"C:\z");
        tree.AddChild(tree.Root, "big", NodeData.File(0, 1000));
        tree.AddChild(tree.Root, "a", NodeData.File(0, 5)); // 1.79°
        tree.AddChild(tree.Root, "b", NodeData.File(0, 5));
        tree.Complete(false);

        var byDefault = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);
        var coarse = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, new SunburstOptions(MinAngle: 3), cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(3, byDefault.Count);
        Assert.AreEqual(2, coarse.Count);
        Assert.AreEqual(SegmentKind.SmallItems, coarse[1].Kind);
        Assert.AreEqual(2, coarse[1].ItemCount);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-01")]
    public void Children_GoLargestFirst_ClockwiseFrom12_ProportionalToSize()
    {
        var tree = new FileTree(@"C:\z");
        var small = tree.AddChild(tree.Root, "small", NodeData.File(0, 1000));
        var large = tree.AddChild(tree.Root, "large", NodeData.File(0, 3000));
        tree.Complete(false);

        var layout = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(large, layout[0].Node);
        Assert.AreEqual(0, layout[0].StartAngle, Tolerance);
        Assert.AreEqual(270, layout[0].Sweep, Tolerance);
        Assert.AreEqual(small, layout[1].Node);
        Assert.AreEqual(270, layout[1].StartAngle, Tolerance);
        Assert.AreEqual(90, layout[1].Sweep, Tolerance);
        Assert.AreEqual("large", layout[0].Name);
        Assert.AreEqual(3000, layout[0].Size);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-01")]
    public void DeeperRings_DivideTheirParentArc_AndAreLimitedByOptions()
    {
        var tree = new FileTree(@"C:\z");
        var parent = tree.Root;
        var folders = new List<NodeId>();
        for (int depth = 0; depth < 6; depth++)
        {
            parent = tree.AddChild(parent, $"d{depth}", NodeData.Directory());
            folders.Add(parent);
            tree.AddChild(parent, $"f{depth}", NodeData.File(0, 4096));
        }

        var side = tree.AddChild(tree.Root, "side", NodeData.File(0, 6 * 4096));
        tree.Complete(false);

        var layout = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);
        var three = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, new SunburstOptions(Rings: 3), cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(5, layout.RingCount);
        Assert.AreEqual(3, three.RingCount);
        var ring1 = layout.Ring(1);
        Assert.HasCount(2, ring1);
        Assert.AreEqual(180, ring1[0].Sweep, Tolerance); // d0 and side are equal; d0 first by name
        Assert.AreEqual(folders[0], ring1[0].Node);
        Assert.AreEqual(side, ring1[1].Node);
        for (int ring = 2; ring <= layout.RingCount; ring++)
        {
            foreach (var s in layout.Ring(ring))
            {
                int parentIndex = layout.IndexOf(s.Parent);
                Assert.IsGreaterThanOrEqualTo(0, parentIndex);
                var p = layout[parentIndex];
                Assert.AreEqual(ring - 1, p.Ring);
                Assert.IsGreaterThanOrEqualTo(p.StartAngle - Tolerance, s.StartAngle);
                Assert.IsLessThanOrEqualTo(p.EndAngle + Tolerance, s.EndAngle);
            }
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-01")]
    public void RingSegments_AreOrderedByStartAngle_AndDoNotOverlap()
    {
        var tree = new FileTree(@"C:\z");
        var random = new Random(7);
        for (int i = 0; i < 20; i++)
        {
            var dir = tree.AddChild(tree.Root, $"d{i}", NodeData.Directory());
            for (int j = 0; j < 30; j++)
            {
                tree.AddChild(dir, $"f{j}", NodeData.File(0, random.Next(1, 100_000)));
            }
        }

        tree.Complete(false);

        var layout = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        for (int ring = 1; ring <= layout.RingCount; ring++)
        {
            var segments = layout.Ring(ring);
            for (int i = 1; i < segments.Length; i++)
            {
                Assert.IsGreaterThanOrEqualTo(segments[i - 1].EndAngle - Tolerance, segments[i].StartAngle);
            }

            Assert.IsLessThanOrEqualTo(360 + Tolerance, segments[^1].EndAngle);
        }

        Assert.AreEqual(layout.Count, layout.RingStart(layout.RingCount) + layout.Ring(layout.RingCount).Length);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public void Branch_IsTheRingOneFolder_FilesHaveNone()
    {
        var tree = new FileTree(@"C:\z");
        var a = tree.AddChild(tree.Root, "a", NodeData.Directory());
        var inA = tree.AddChild(a, "x", NodeData.File(0, 3000));
        var b = tree.AddChild(tree.Root, "b", NodeData.Directory());
        tree.AddChild(b, "y", NodeData.File(0, 2000));
        var file = tree.AddChild(tree.Root, "z", NodeData.File(0, 2500));
        tree.Complete(false);

        var layout = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(0, layout[layout.IndexOf(a)].Branch);
        Assert.AreEqual(1, layout[layout.IndexOf(b)].Branch);
        Assert.AreEqual(-1, layout[layout.IndexOf(file)].Branch);
        Assert.AreEqual(0, layout[layout.IndexOf(inA)].Branch);
        Assert.AreEqual(SegmentKind.Folder, layout[layout.IndexOf(a)].Kind);
        Assert.AreEqual(SegmentKind.File, layout[layout.IndexOf(file)].Kind);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-10")]
    public void UnaccountedSpace_IsShownOnDisk_NotInLogicalMode()
    {
        var tree = new FileTree(@"C:\");
        tree.AddChild(tree.Root, "data.bin", NodeData.File(4096, 4096));
        tree.Complete(false);
        var unaccounted = tree.SetUnaccounted(4096);

        var onDisk = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);
        var logical = SunburstLayout.Build(tree, tree.Root, SizeMode.Logical, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(SegmentKind.Unaccounted, onDisk[onDisk.IndexOf(unaccounted)].Kind);
        Assert.AreEqual(-1, logical.IndexOf(unaccounted));
        Assert.AreEqual(1, logical.Count);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-09")]
    public void AdditionalHardLinks_AreNotDrawn()
    {
        var shared = new UInt128(1, 42);
        var link = new NodeData(4096, 4096, FileAttributeBits.Archive, 0, 0, shared, NodeTraits.None);
        var tree = new FileTree(@"C:\");
        var a = tree.AddChild(tree.Root, "A", NodeData.Directory());
        var b = tree.AddChild(tree.Root, "B", NodeData.Directory());
        var inB = tree.AddChild(b, "x.dll", link);
        var inA = tree.AddChild(a, "x.dll", link);
        tree.RegisterHardLink(inA);
        tree.RegisterHardLink(inB);
        tree.Complete(true);

        var layout = SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        Assert.HasCount(1, layout.Ring(2));
        Assert.AreEqual(inA, layout.Ring(2)[0].Node);
        Assert.AreEqual(-1, layout.IndexOf(b)); // its only file is counted at A
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-08")]
    public void OtherSizeMode_IsOrderedBySizeOfThatMode()
    {
        var tree = new FileTree(@"C:\z");
        var compressed = tree.AddChild(tree.Root, "compressed", NodeData.File(10_000, 1000));
        var sparse = tree.AddChild(tree.Root, "plain", NodeData.File(2000, 4000));
        tree.Complete(false, SizeMode.Allocated);

        var logical = SunburstLayout.Build(tree, tree.Root, SizeMode.Logical, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(compressed, logical[0].Node);
        Assert.AreEqual(sparse, logical[1].Node);
        Assert.AreEqual(SizeMode.Logical, logical.Mode);
        Assert.AreEqual(12_000, logical.FocusSize);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-01")]
    public void Layout_RemembersModelVersion_AndFocus()
    {
        var tree = new FileTree(@"C:\z");
        var dir = tree.AddChild(tree.Root, "d", NodeData.Directory());
        tree.AddChild(dir, "f", NodeData.File(0, 10));
        tree.Complete(false);

        var layout = SunburstLayout.Build(tree, dir, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(tree.ModelVersion, layout.ModelVersion);
        Assert.AreEqual(dir, layout.Focus);
        Assert.AreEqual(dir, layout[0].Parent);
        Assert.AreEqual(-1, layout.IndexOf(NodeId.None));
    }

    [TestMethod]
    public void FileFocus_HasNoRings()
    {
        var tree = new FileTree(@"C:\z");
        var file = tree.AddChild(tree.Root, "f", NodeData.File(0, 10));
        tree.Complete(false);

        Assert.IsTrue(SunburstLayout.Build(tree, file, SizeMode.Allocated, cancellationToken: TestContext.CancellationToken).IsEmpty);
    }

    [TestMethod]
    public void Cancelled_Throws()
    {
        var tree = new FileTree(@"C:\z");
        tree.AddChild(tree.Root, "f", NodeData.File(0, 10));
        tree.Complete(false);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => SunburstLayout.Build(tree, tree.Root, SizeMode.Allocated, cancellationToken: cancel.Token));
    }

    [TestMethod]
    public void Empty_HasNothing()
    {
        Assert.IsTrue(SunburstLayout.Empty.IsEmpty);
        Assert.AreEqual(0, SunburstLayout.Empty.RingCount);
        Assert.IsTrue(SunburstLayout.Empty.Focus.IsNone);
        Assert.IsEmpty(SunburstLayout.Empty.Ring(1));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-01")]
    public void Options_AreClampedToAllowedRanges()
    {
        Assert.AreEqual(new SunburstOptions(3, 0.5), new SunburstOptions(1, 0.1).Clamped());
        Assert.AreEqual(new SunburstOptions(8, 3), new SunburstOptions(20, 10).Clamped());
        Assert.AreEqual(SunburstOptions.Default, new SunburstOptions(5, double.NaN).Clamped());
    }
}
