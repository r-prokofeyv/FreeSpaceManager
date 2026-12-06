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
        Assert.IsTrue(used.Contains("Chart_SmallItemsFormat"), "the scan must see the keys");

        foreach (string language in new[] { "en-US", "ru-RU" })
        {
            var missing = used.Except(Keys(root, language)).Order(StringComparer.Ordinal).ToArray();
            Assert.IsEmpty(missing, $"{language}: {string.Join(", ", missing)}");
        }
    }
}
