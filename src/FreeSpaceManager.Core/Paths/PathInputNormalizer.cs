using System.Text;

namespace FreeSpaceManager.Core.Paths;

/// <summary>Reason the entered path was rejected (message text is in the UI .resw).</summary>
public enum PathInputError
{
    None = 0,

    /// <summary>Empty input.</summary>
    Empty,

    /// <summary>Relative path (including <c>C:folder</c> and <c>\folder</c>).</summary>
    Relative,

    /// <summary><c>shell:…</c>.</summary>
    ShellNamespace,

    /// <summary><c>file://…</c>.</summary>
    FileUri,

    /// <summary>Another URI scheme (<c>http://…</c> etc.).</summary>
    UnsupportedScheme,

    /// <summary>Invalid characters in a name (<c>&lt;&gt;"|?*:</c>, control characters).</summary>
    InvalidCharacters,

    /// <summary>Unsupported form (<c>\\?\Volume{…}</c>, incomplete UNC etc.).</summary>
    Unsupported,
}

/// <summary>Path normalization result.</summary>
/// <param name="Path">Path in display form (without <c>\\?\</c>), or <see langword="null"/> on error.</param>
/// <param name="Error">Rejection reason.</param>
/// <param name="IsUnc">The path is UNC (<c>\\server\share…</c>).</param>
public readonly record struct PathInputResult(string? Path, PathInputError Error, bool IsUnc)
{
    public bool IsValid => Error == PathInputError.None;
}

/// <summary>
/// Normalization of a path entered by the user or coming from the command line (FR-SCAN-02).
/// Path existence is not checked (the scanner does that). Whitespace around the whole input is trimmed; segments inside
/// are not "trimmed" — trailing dots and spaces in names are kept (NFR-REL-01), unlike Path.GetFullPath.
/// </summary>
public static class PathInputNormalizer
{
    private static readonly System.Buffers.SearchValues<char> InvalidNameChars =
        System.Buffers.SearchValues.Create("<>\"|?*:\0\u0001\u0002\u0003\u0004\u0005\u0006\u0007\b\t\n\u000B\f\r\u000E\u000F" +
        "\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019\u001A\u001B\u001C\u001D\u001E\u001F");

    /// <param name="input">User input or CLI argument.</param>
    /// <param name="expandEnvironment">Environment variable expansion (default <see cref="Environment.ExpandEnvironmentVariables"/>).</param>
    public static PathInputResult Normalize(string? input, Func<string, string>? expandEnvironment = null)
    {
        string s = (input ?? string.Empty).Trim().Trim('"').Trim();
        if (s.Length == 0)
        {
            return Fail(PathInputError.Empty);
        }

        if (s.Contains('%', StringComparison.Ordinal))
        {
            s = (expandEnvironment ?? Environment.ExpandEnvironmentVariables)(s).Trim();
        }

        var unsupported = CheckNamespaceAndScheme(s);
        if (unsupported != PathInputError.None)
        {
            return Fail(unsupported);
        }

        s = s.Replace('/', '\\');
        if (!TryStripDevicePrefix(ref s))
        {
            return Fail(PathInputError.Unsupported);
        }

        return s.StartsWith(@"\\", StringComparison.Ordinal) ? NormalizeUnc(s) : NormalizeDrivePath(s);
    }

    /// <summary>A bare drive letter or a path rooted on a drive; anything else is relative.</summary>
    private static PathInputResult NormalizeDrivePath(string s)
    {
        if (s.Length == 2 && IsDriveLetter(s))
        {
            return new PathInputResult(char.ToUpperInvariant(s[0]) + @":\", PathInputError.None, false);
        }

        if (!IsDriveRooted(s))
        {
            return Fail(PathInputError.Relative);
        }

        var segments = new List<string>();
        var error = AppendSegments(s.AsSpan(3), segments);
        if (error != PathInputError.None)
        {
            return Fail(error);
        }

        string drive = char.ToUpperInvariant(s[0]) + @":\";
        return new PathInputResult(drive + string.Join('\\', segments), PathInputError.None, false);
    }

    /// <summary>Input that is not a file system path: a shell namespace, a <c>file:</c> URI or another URI scheme.</summary>
    private static PathInputError CheckNamespaceAndScheme(string s)
    {
        if (s.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
        {
            return PathInputError.ShellNamespace;
        }

        if (s.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return PathInputError.FileUri;
        }

        return HasUriScheme(s) ? PathInputError.UnsupportedScheme : PathInputError.None;
    }

    /// <summary>
    /// Prefixes <c>\\?\</c> and <c>\\.\</c> are stripped for display; the scanner adds <c>\\?\</c> itself
    /// (<see cref="ToExtendedPath"/>). <see langword="false"/> — behind the prefix there is neither a drive nor a UNC path.
    /// </summary>
    private static bool TryStripDevicePrefix(ref string s)
    {
        if (s.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) || s.StartsWith(@"\\.\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            s = @"\\" + s[8..];
            return true;
        }

        if (!s.StartsWith(@"\\?\", StringComparison.Ordinal) && !s.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return true;
        }

        s = s[4..];
        return IsDriveRooted(s) || (s.Length == 2 && IsDriveLetter(s));
    }

    /// <summary>Internal form for the Win32 API: <c>\\?\D:\…</c> or <c>\\?\UNC\server\share\…</c>.</summary>
    public static string ToExtendedPath(string displayPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(displayPath);
        if (displayPath.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            return displayPath;
        }

        return displayPath.StartsWith(@"\\", StringComparison.Ordinal)
            ? @"\\?\UNC\" + displayPath[2..]
            : @"\\?\" + displayPath;
    }

    /// <summary>Inverse of <see cref="ToExtendedPath"/>: <c>\\?\D:\…</c> → <c>D:\…</c>, <c>\\?\UNC\server\…</c> → <c>\\server\…</c>.</summary>
    public static string ToDisplayPath(string extendedPath)
    {
        ArgumentNullException.ThrowIfNull(extendedPath);
        if (extendedPath.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
        {
            return @"\\" + extendedPath[8..];
        }

        return extendedPath.StartsWith(@"\\?\", StringComparison.Ordinal) ? extendedPath[4..] : extendedPath;
    }

    /// <summary>
    /// Share root <c>\\server\share\</c> of a normalized UNC display path (ARC-07: the volume of a UNC scan), or
    /// <see langword="null"/> if the path is not UNC.
    /// </summary>
    public static string? GetUncShareRoot(string displayPath)
    {
        ArgumentNullException.ThrowIfNull(displayPath);
        if (!displayPath.StartsWith(@"\\", StringComparison.Ordinal) || displayPath.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            return null;
        }

        int server = displayPath.IndexOf('\\', 2);
        if (server <= 2 || server == displayPath.Length - 1)
        {
            return null;
        }

        int share = displayPath.IndexOf('\\', server + 1);
        return (share < 0 ? displayPath : displayPath[..share]) + @"\";
    }

    private static PathInputResult NormalizeUnc(string s)
    {
        var segments = new List<string>();
        var error = AppendSegments(s.AsSpan(2), segments, allowDotSegments: false);
        if (error != PathInputError.None)
        {
            return Fail(error);
        }

        if (segments.Count < 2)
        {
            return Fail(PathInputError.Unsupported);
        }

        var server = segments[0];
        var share = segments[1];
        segments.RemoveRange(0, 2);
        ResolveDots(segments);

        var sb = new StringBuilder(@"\\").Append(server).Append('\\').Append(share);
        foreach (var segment in segments)
        {
            sb.Append('\\').Append(segment);
        }

        return new PathInputResult(sb.ToString(), PathInputError.None, true);
    }

    private static PathInputError AppendSegments(ReadOnlySpan<char> rest, List<string> segments, bool allowDotSegments = true)
    {
        foreach (var range in rest.Split('\\'))
        {
            var segment = rest[range];
            if (segment.IsEmpty)
            {
                continue;
            }

            if (segment.ContainsAny(InvalidNameChars))
            {
                return PathInputError.InvalidCharacters;
            }

            segments.Add(segment.ToString());
        }

        if (allowDotSegments)
        {
            ResolveDots(segments);
        }

        return PathInputError.None;
    }

    /// <summary>Lexical resolution of "." and ".." (never goes above the root).</summary>
    private static void ResolveDots(List<string> segments)
    {
        var result = new List<string>(segments.Count);
        foreach (var segment in segments)
        {
            if (segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (result.Count > 0)
                {
                    result.RemoveAt(result.Count - 1);
                }

                continue;
            }

            result.Add(segment);
        }

        segments.Clear();
        segments.AddRange(result);
    }

    private static bool IsDriveLetter(string s) => char.IsAsciiLetter(s[0]) && s[1] == ':';

    private static bool IsDriveRooted(string s) => s.Length >= 3 && IsDriveLetter(s) && s[2] == '\\';

    /// <summary>URI scheme: a letter, then ≥ 1 characters [A-Za-z0-9+.-], then ':' (a single letter + ':' is a drive).</summary>
    private static bool HasUriScheme(string s)
    {
        int colon = s.IndexOf(':', StringComparison.Ordinal);
        if (colon < 2 || !char.IsAsciiLetter(s[0]))
        {
            return false;
        }

        for (int i = 1; i < colon; i++)
        {
            char c = s[i];
            if (!char.IsAsciiLetterOrDigit(c) && c is not '+' and not '.' and not '-')
            {
                return false;
            }
        }

        return true;
    }

    private static PathInputResult Fail(PathInputError error) => new(null, error, false);
}
