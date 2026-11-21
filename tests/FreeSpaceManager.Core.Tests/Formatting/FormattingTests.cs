using System.Globalization;

using FreeSpaceManager.Core.Formatting;

namespace FreeSpaceManager.Core.Tests.Formatting;

[TestClass]
public sealed class FormattingTests
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");
    private static readonly string[] RuSuffixes = ["Б", "КБ", "МБ", "ГБ", "ТБ", "ПБ"];
    private static readonly string[] EnSuffixes = ["B", "KB", "MB", "GB", "TB", "PB"];

    [TestMethod]
    [TestProperty("Requirement", "NFR-L10N-01")]
    [DataRow(0L, "0 B")]
    [DataRow(999L, "999 B")]
    [DataRow(1000L, "0.98 KB")]
    [DataRow(1024L, "1.00 KB")]
    [DataRow(1536L, "1.50 KB")]
    [DataRow(10_240L, "10.0 KB")]
    [DataRow(102_400L, "100 KB")]
    [DataRow(1_023_000L, "999 KB")]
    [DataRow(1_024_000L, "0.98 MB")]
    [DataRow(1_048_064L, "1.00 MB")] // 1023,5 КБ → округление до 1000+ → следующая единица
    [DataRow(429_180_000_000L, "400 GB")]
    [DataRow(1_099_511_627_776L, "1.00 TB")]
    public void Binary_ThreeSignificantDigits_En(long bytes, string expected)
    {
        var f = new SizeFormatter(EnSuffixes, En);
        Assert.AreEqual(expected, f.Format(bytes));
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-L10N-01")]
    public void Binary_RuCulture_UsesCommaAndLocalizedSuffix()
    {
        var f = new SizeFormatter(RuSuffixes, Ru);
        Assert.AreEqual("13,6 ГБ", f.Format(14_602_888_806L));
        Assert.AreEqual("512 Б", f.Format(512));
        Assert.AreEqual(SizeUnits.Binary, f.Units);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SET-01")]
    public void SI_UsesPowersOfThousand()
    {
        var f = new SizeFormatter(["B", "kB", "MB", "GB"], En, SizeUnits.SI);
        Assert.AreEqual("1.00 kB", f.Format(1000));
        Assert.AreEqual("1.50 MB", f.Format(1_500_000));
        Assert.AreEqual("1000 GB", f.Format(1_000_000_000_000)); // последняя единица — без перехода
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-L10N-01")]
    public void Negative_And_Max_DoNotThrow()
    {
        var f = new SizeFormatter(EnSuffixes, En);
        Assert.AreEqual("-1.00 KB", f.Format(-1024));
        Assert.IsTrue(f.Format(long.MaxValue).EndsWith(" PB", StringComparison.Ordinal));
        Assert.IsTrue(f.Format(long.MinValue).StartsWith('-'));
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-L10N-01")]
    public void Constructor_RejectsTooFewSuffixes()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new SizeFormatter(["B"], En));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-MODEL-02")]
    [DataRow(0L, 0L, "—")]
    [DataRow(5L, 0L, "—")]
    [DataRow(0L, 100L, "0.0%")]
    [DataRow(1L, 10_000L, "< 0.1%")]
    [DataRow(1L, 1000L, "0.1%")]
    [DataRow(1234L, 10_000L, "12.3%")]
    [DataRow(100L, 100L, "100.0%")]
    public void Percent_En(long part, long whole, string expected)
    {
        Assert.AreEqual(expected, DisplayFormat.Percent(part, whole, En));
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-L10N-01")]
    public void Percent_Ru()
    {
        Assert.AreEqual("< 0,1%", DisplayFormat.Percent(1, 100_000, Ru));
        Assert.AreEqual("4,2%", DisplayFormat.Percent(42, 1000, Ru));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-01")]
    [DataRow(0L, 0L, 0d)]
    [DataRow(5L, 0L, 0d)]
    [DataRow(-1L, 10L, 0d)]
    [DataRow(5L, 10L, 0.5d)]
    [DataRow(20L, 10L, 1d)]
    public void Fraction(long part, long whole, double expected)
    {
        Assert.AreEqual(expected, DisplayFormat.Fraction(part, whole), 1e-9);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-LIST-01")]
    public void ShortDate_FromFileTime_AndEmptyForMissing()
    {
        long ft = new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Local).ToFileTime();
        Assert.AreEqual("18.11.2026", DisplayFormat.ShortDate(ft, Ru));
        Assert.AreEqual(string.Empty, DisplayFormat.ShortDate(0, Ru));
        Assert.AreEqual(string.Empty, DisplayFormat.ShortDate(long.MaxValue, Ru));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-03")]
    public void MiddleEllipsis_KeepsHeadAndTail()
    {
        Assert.AreEqual(@"C:\a", DisplayFormat.MiddleEllipsis(@"C:\a", 10));
        string s = DisplayFormat.MiddleEllipsis(@"C:\Users\me\AppData\Local\file.txt", 15);
        Assert.AreEqual(15, s.Length);
        Assert.IsTrue(s.StartsWith(@"C:\Use", StringComparison.Ordinal));
        Assert.IsTrue(s.EndsWith("ile.txt", StringComparison.Ordinal));
        Assert.Contains('…', s);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DisplayFormat.MiddleEllipsis("abc", 2));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-SCAN-03")]
    public void Elapsed_MinutesAndHours()
    {
        Assert.AreEqual("0:24", DisplayFormat.Elapsed(TimeSpan.FromSeconds(24.7), En));
        Assert.AreEqual("12:05", DisplayFormat.Elapsed(TimeSpan.FromSeconds(725), En));
        Assert.AreEqual("1:02:03", DisplayFormat.Elapsed(new TimeSpan(1, 2, 3), En));
        Assert.AreEqual("0:00", DisplayFormat.Elapsed(TimeSpan.FromSeconds(-5), En));
    }
}
