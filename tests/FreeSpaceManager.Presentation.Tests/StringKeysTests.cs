using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FreeSpaceManager.Presentation.Tests;

/// <summary>
/// Every string key the ViewModels ask for exists in both languages (NFR-L10N-01). <see cref="FakeStrings"/> answers any key,
/// so without this check a missing resource shows up only in the app — as a crash (<c>NamedResource Not Found</c>).
/// </summary>
[TestClass]
public sealed partial class StringKeysTests
{
    [GeneratedRegex("""(?:GetString|Format)\(\s*"(?<key>[A-Za-z]+_[A-Za-z_]+)"\s*[,)]""")]
    private static partial Regex KeyUse();

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "FreeSpaceManager.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root not found");
    }

    private static HashSet<string> Keys(string root, string language) =>
        [.. XDocument.Load(Path.Combine(root, "src", "FreeSpaceManager.App", "Strings", language, "Resources.resw"))
            .Root!.Elements("data").Select(e => (string)e.Attribute("name")!)];

    [TestMethod]
    [TestProperty("Requirement", "NFR-L10N-01")]
    public void KeysUsedByViewModels_ExistInBothLanguages()
    {
        string root = RepoRoot();
        var used = Directory.EnumerateFiles(Path.Combine(root, "src", "FreeSpaceManager.Presentation"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => KeyUse().Matches(File.ReadAllText(f)).Select(m => m.Groups["key"].Value))
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("Chart_SmallItemsFormat", used, "the scan must see the keys");

        foreach (string language in UiLanguage.Supported)
        {
            var missing = used.Except(Keys(root, language)).Order(StringComparer.Ordinal).ToArray();
            Assert.IsEmpty(missing, $"{language}: {string.Join(", ", missing)}");
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-L10N-01")]
    public void StringFolders_AreTheSupportedLanguages()
    {
        var folders = Directory.EnumerateDirectories(Path.Combine(RepoRoot(), "src", "FreeSpaceManager.App", "Strings"))
            .Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray();
        CollectionAssert.AreEqual(UiLanguage.Supported.Order(StringComparer.Ordinal).ToArray(), folders);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-L10N-01")]
    public void EveryLanguage_HasTheKeysAndPlaceholdersOfEnglish()
    {
        string root = RepoRoot();
        var english = Values(root, UiLanguage.Fallback);
        foreach (string language in UiLanguage.Supported.Where(l => l != UiLanguage.Fallback))
        {
            var values = Values(root, language);
            var missing = english.Keys.Except(values.Keys).Order(StringComparer.Ordinal).ToArray();
            var extra = values.Keys.Except(english.Keys).Order(StringComparer.Ordinal).ToArray();
            Assert.IsEmpty(missing, $"{language} lacks: {string.Join(", ", missing)}");
            Assert.IsEmpty(extra, $"{language} has extra: {string.Join(", ", extra)}");
            foreach (var (key, value) in english)
            {
                Assert.AreEqual(Placeholders(value), Placeholders(values[key]), $"{language} {key}: placeholders differ");
                Assert.IsFalse(string.IsNullOrWhiteSpace(values[key]) && !string.IsNullOrWhiteSpace(value), $"{language} {key}: empty");
            }

            int suffixes = english["Size_Suffixes"].Split(';').Length;
            Assert.HasCount(suffixes, values["Size_Suffixes"].Split(';'), $"{language} Size_Suffixes");
        }
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-L10N-01")]
    public void StoreManifest_DeclaresEveryLanguage()
    {
        var ns = XNamespace.Get("http://schemas.microsoft.com/appx/manifest/foundation/windows10");
        var declared = XDocument.Load(Path.Combine(RepoRoot(), "src", "FreeSpaceManager.App", "Store", "Package.appxmanifest.in"))
            .Descendants(ns + "Resource").Select(e => (string)e.Attribute("Language")!).ToArray();
        CollectionAssert.AreEquivalent(UiLanguage.Supported.ToArray(), declared);
    }

    [TestMethod]
    [TestProperty("Requirement", "NFR-L10N-01")]
    public void SatelliteResourceLanguages_AreTheSupportedLanguages()
    {
        // The property also filters the .resw files that reach the app PRI: a language missing here silently falls back to English.
        string value = XDocument.Load(Path.Combine(RepoRoot(), "Directory.Build.props"))
            .Descendants("SatelliteResourceLanguages").Single().Value;
        CollectionAssert.AreEquivalent(UiLanguage.Supported.ToArray(), value.Split(';', StringSplitOptions.TrimEntries));
    }

    [GeneratedRegex(@"\{\d+(?:[,:][^}]*)?\}")]
    private static partial Regex Placeholder();

    private static string Placeholders(string value) =>
        string.Join(' ', Placeholder().Matches(value).Select(m => m.Value).Order(StringComparer.Ordinal));

    private static Dictionary<string, string> Values(string root, string language) =>
        XDocument.Load(Path.Combine(root, "src", "FreeSpaceManager.App", "Strings", language, "Resources.resw"))
            .Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? string.Empty, StringComparer.Ordinal);
}
