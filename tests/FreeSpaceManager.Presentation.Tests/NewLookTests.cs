using FreeSpaceManager.Core.Volumes;
using FreeSpaceManager.Presentation.Services;
using FreeSpaceManager.Presentation.ViewModels;

using static FreeSpaceManager.Presentation.Tests.ResultsTestHelpers;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>What the main window shows from the view models (UX-02, UX-07).</summary>
[TestClass]
public sealed class NewLookTests
{
    private readonly FakeActions _fake = new();

    private async Task<ResultsViewModel> CreateAsync(VolumeInfo? volume = null)
    {
        var r = new ResultsViewModel(
            Trees.Result(Trees.Sample()), new DisplayContext(new FakeStrings()), null, _fake.Services, volumeInfo: volume);
        await Task.WhenAll(r.ChartLoad, r.ContentLoad);
        return r;
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-01")]
    public async Task VolumeSpace_UsedFreeTotalColumns_HiddenWithoutVolumeInfo()
    {
        var with = await CreateAsync(FakeVolumeService.Ready(@"D:\", total: 1000, free: 300));
        Assert.IsTrue(with.HasVolumeSpace);
        Assert.AreEqual("700 B", with.VolumeUsedText);
        Assert.AreEqual("300 B", with.VolumeFreeText);
        Assert.AreEqual("0.98 KB", with.VolumeTotalText);
        Assert.AreEqual(70, with.VolumeUsedPercent, 0.001);
        Assert.IsFalse(with.IsVolumeLowSpace);

        var network = await CreateAsync();
        Assert.IsFalse(network.HasVolumeSpace);

        var gone = await CreateAsync(VolumeInfo.Unavailable(@"D:\", VolumeStatus.NotReady, 21));
        Assert.IsFalse(gone.HasVolumeSpace);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-01")]
    [DataRow(99L, true)]
    [DataRow(100L, false)]
    public async Task VolumeSpace_CriticalUnderTenPercentFree(long free, bool critical)
    {
        var r = await CreateAsync(FakeVolumeService.Ready(@"D:\", total: 1000, free: free));
        Assert.AreEqual(critical, r.IsVolumeLowSpace);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public async Task SegmentOf_OwnSegmentOnly_NoneWhenDetached()
    {
        var r = await CreateAsync();
        var big = Trees.Find(r.Tree, "big");

        Assert.AreEqual(IndexOf(r, "big"), r.Chart.SegmentOf(big));
        Assert.AreEqual(-1, r.Chart.SegmentOf(Trees.Find(r.Tree, "empty"))); // 0 B is not drawn: a neutral bar

        r.Detach();
        Assert.AreEqual(-1, r.Chart.SegmentOf(big));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-01")]
    public async Task Contents_CountAndSortLabel_FollowTheList()
    {
        var r = await CreateAsync();
        Assert.AreEqual("Content_CountFormat(4)", r.Content.CountText);
        Assert.AreEqual("Content_SortBySize", r.Content.SortText);
        string down = r.Content.SortGlyph;

        await r.Content.SortBySizeAsync();
        Assert.AreNotEqual(down, r.Content.SortGlyph, "the current order chosen again flips the direction");

        await r.Content.SortByNameAsync();
        Assert.AreEqual("Content_SortByName", r.Content.SortText);
        await r.Content.SortByFilesAsync();
        Assert.AreEqual("Content_SortByFiles", r.Content.SortText);
        await r.Content.SortByModifiedAsync();
        Assert.AreEqual("Content_SortByModified", r.Content.SortText);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-01")]
    public async Task ContentRow_SecondLine_FilesAndDate()
    {
        var r = await CreateAsync();

        Assert.StartsWith("Focus_FilesFormat(2)", r.Content.Items.Single(i => i.Name == "big").DetailText);
        Assert.AreEqual("1/1/2024", r.Content.Items.Single(i => i.Name == "z.txt").DetailText);
    }
}
