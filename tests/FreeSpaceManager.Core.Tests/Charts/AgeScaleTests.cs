using FreeSpaceManager.Core.Charts;

namespace FreeSpaceManager.Core.Tests.Charts;

[TestClass]
public sealed class AgeScaleTests
{
    private static readonly long Now = new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    [DataRow(0, 0)]
    [DataRow(29, 0)]
    [DataRow(30, 1)]
    [DataRow(181, 1)]
    [DataRow(182, 2)]
    [DataRow(364, 2)]
    [DataRow(365, 3)]
    [DataRow(729, 3)]
    [DataRow(730, 4)]
    [DataRow(1825, 4)]
    [DataRow(1826, 5)]
    [DataRow(20000, 5)]
    public void Step_FollowsTheFixedEdges(int days, int step) =>
        Assert.AreEqual(step, AgeScale.Step(Now - (days * TimeSpan.TicksPerDay), Now));

    [TestMethod]
    [TestProperty("Requirement", "FR-VIZ-05")]
    public void FutureDateIsNew_MissingDateHasNoStep()
    {
        Assert.AreEqual(0, AgeScale.Step(Now + TimeSpan.TicksPerDay, Now));
        Assert.AreEqual(-1, AgeScale.Step(0, Now));
        Assert.AreEqual(-1, AgeScale.Step(-5, Now));
    }
}
