using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;

using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Core.Categories;

/// <summary>
/// File category by attributes and extension (FR-LIST-03, ARC-10). Order: 1) <c>System</c> attribute; 2) the short built-in
/// correction table <c>categories.json</c> (only where Windows is silent or wrong); 3) the Windows hint
/// (<see cref="IFileTypeHint"/>, the main source); 4) <see cref="FileCategory.Other"/>.
/// Steps 2–4 are cached per extension. Thread-safe.
/// </summary>
public sealed class FileCategoryClassifier
{
    private const string ResourceName = "FreeSpaceManager.Core.Categories.categories.json";

    private static readonly Lazy<CategoryTable> BuiltIn = new(() => CategoryTable.Parse(ReadBuiltIn()));

    private readonly CategoryTable _table;
    private readonly IFileTypeHint? _hint;
    private readonly ConcurrentDictionary<string, FileCategory> _cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Classifier on the built-in table.</summary>
    public FileCategoryClassifier(IFileTypeHint? hint = null)
        : this(BuiltIn.Value, hint)
    {
    }

    private FileCategoryClassifier(CategoryTable table, IFileTypeHint? hint)
    {
        _table = table;
        _hint = hint;
    }

    /// <summary>Built-in table only, no Windows hint (tests, fallback).</summary>
    public static FileCategoryClassifier Default { get; } = new();

    /// <summary>Table version (<c>version</c> in the JSON).</summary>
    public int Version => _table.Version;

    /// <summary>Extensions of the correction table (lower case, no dot) and their categories.</summary>
    public IReadOnlyDictionary<string, FileCategory> Table => _table.Extensions;

    /// <summary>Classifier on a table given as JSON (tests).</summary>
    public static FileCategoryClassifier FromJson(string json, IFileTypeHint? hint = null) => new(CategoryTable.Parse(json), hint);

    /// <summary>Category color: 0xAARRGGBB.</summary>
    public uint GetColor(FileCategory category) => _table.Colors[(int)category];

    /// <summary>Category of a file with <paramref name="attributes"/> (FILE_ATTRIBUTE_*) and <paramref name="extension"/>.</summary>
    public FileCategory Classify(uint attributes, string extension) =>
        (attributes & FileAttributeBits.System) != 0 ? FileCategory.System : ClassifyExtension(extension);

    /// <summary>Steps 2–4: category by extension (lower case or not, no dot; "" — no extension).</summary>
    public FileCategory ClassifyExtension(string extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        if (extension.Length == 0)
        {
            return FileCategory.Other;
        }

        if (_table.Extensions.TryGetValue(extension, out var category))
        {
            return category;
        }

        return _cache.GetOrAdd(extension, static (ext, hint) => hint?.GetCategory(ext) ?? FileCategory.Other, _hint);
    }

    /// <summary>
    /// Category of every extension id of <paramref name="tree"/> (steps 2–4); the <c>System</c> attribute is applied per file by
    /// <see cref="Classify(FileCategory[], int, uint)"/>. The caller guarantees no concurrent mutation (FR-MODEL-01).
    /// </summary>
    public FileCategory[] MapExtensions(FileTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var map = new FileCategory[tree.ExtensionCount];
        for (int i = 0; i < map.Length; i++)
        {
            map[i] = ClassifyExtension(tree.GetExtensionAt(i));
        }

        return map;
    }

    /// <summary>Category of a file by an extension map from <see cref="MapExtensions"/>.</summary>
    public static FileCategory Classify(FileCategory[] map, int extensionId, uint attributes)
    {
        ArgumentNullException.ThrowIfNull(map);
        return (attributes & FileAttributeBits.System) != 0 ? FileCategory.System : map[extensionId];
    }

    private static string ReadBuiltIn()
    {
        using var stream = typeof(FileCategoryClassifier).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("Missing resource " + ResourceName);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private sealed class CategoryTable
    {
        private CategoryTable(int version, Dictionary<string, FileCategory> extensions, uint[] colors)
        {
            Version = version;
            Extensions = extensions;
            Colors = colors;
        }

        public int Version { get; }

        public Dictionary<string, FileCategory> Extensions { get; }

        public uint[] Colors { get; }

        /// <summary>Strict parse: unknown category, duplicate extension, bad color — an exception (the table is a build artifact).</summary>
        public static CategoryTable Parse(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            int version = root.GetProperty("version").GetInt32();
            var extensions = new Dictionary<string, FileCategory>(StringComparer.OrdinalIgnoreCase);
            var colors = new uint[Enum.GetValues<FileCategory>().Length];
            // "using": foreach disposes the copy GetEnumerator() returns, not the ArrayEnumerator itself.
            using var categories = root.GetProperty("categories").EnumerateArray();
            foreach (var item in categories)
            {
                string id = item.GetProperty("id").GetString() ?? string.Empty;
                if (!Enum.TryParse<FileCategory>(id, ignoreCase: false, out var category) || !Enum.IsDefined(category))
                {
                    throw new FormatException("Unknown category: " + id);
                }

                colors[(int)category] = ParseColor(item.GetProperty("color").GetString());
                using var extensionList = item.GetProperty("extensions").EnumerateArray();
                foreach (var ext in extensionList)
                {
                    string value = ext.GetString() ?? string.Empty;
                    if (value.Length == 0 || value[0] == '.' || !extensions.TryAdd(value, category))
                    {
                        throw new FormatException("Invalid or duplicate extension: " + value);
                    }
                }
            }

            return new CategoryTable(version, extensions, colors);
        }

        private static uint ParseColor(string? value)
        {
            if (value is not { Length: 7 } || value[0] != '#'
                || !uint.TryParse(value.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb))
            {
                throw new FormatException("Invalid color: " + value);
            }

            return 0xFF000000 | rgb;
        }
    }
}
