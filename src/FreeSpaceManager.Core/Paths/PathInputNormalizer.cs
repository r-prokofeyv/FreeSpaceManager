using System.Text;

namespace FreeSpaceManager.Core.Paths;

/// <summary>Причина отклонения введённого пути (текст сообщения — в .resw UI).</summary>
public enum PathInputError
{
    None = 0,

    /// <summary>Пустой ввод.</summary>
    Empty,

    /// <summary>Относительный путь (в том числе <c>C:folder</c> и <c>\folder</c>).</summary>
    Relative,

    /// <summary><c>shell:…</c>.</summary>
    ShellNamespace,

    /// <summary><c>file://…</c>.</summary>
    FileUri,

    /// <summary>Другая схема URI (<c>http://…</c> и т. п.).</summary>
    UnsupportedScheme,

    /// <summary>Недопустимые символы в имени (<c>&lt;&gt;"|?*:</c>, управляющие).</summary>
    InvalidCharacters,

    /// <summary>Неподдерживаемая форма (<c>\\?\Volume{…}</c>, неполный UNC и т. п.).</summary>
    Unsupported,
}

/// <summary>Результат нормализации пути.</summary>
/// <param name="Path">Путь в отображаемой форме (без <c>\\?\</c>) или <see langword="null"/> при ошибке.</param>
/// <param name="Error">Причина отклонения.</param>
/// <param name="IsUnc">Путь — UNC (<c>\\server\share…</c>).</param>
public readonly record struct PathInputResult(string? Path, PathInputError Error, bool IsUnc)
{
    public bool IsValid => Error == PathInputError.None;
}

/// <summary>
/// Нормализация пути, введённого пользователем или пришедшего из командной строки (FR-SCAN-02).
/// Существование пути не проверяется (это делает сканер). Пробелы по краям всего ввода снимаются; внутри сегменты
/// не «обрезаются» — точки и пробелы в конце имён сохраняются (NFR-REL-01), в отличие от Path.GetFullPath.
/// </summary>
public static class PathInputNormalizer
{
    private static readonly System.Buffers.SearchValues<char> InvalidNameChars =
        System.Buffers.SearchValues.Create("<>\"|?*:\0\u0001\u0002\u0003\u0004\u0005\u0006\u0007\b\t\n\u000B\f\r\u000E\u000F\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019\u001A\u001B\u001C\u001D\u001E\u001F");

    /// <param name="input">Ввод пользователя или аргумент CLI.</param>
    /// <param name="expandEnvironment">Раскрытие переменных окружения (по умолчанию <see cref="Environment.ExpandEnvironmentVariables"/>).</param>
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

        if (s.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
        {
            return Fail(PathInputError.ShellNamespace);
        }

        if (s.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return Fail(PathInputError.FileUri);
        }

        if (HasUriScheme(s))
        {
            return Fail(PathInputError.UnsupportedScheme);
        }

        s = s.Replace('/', '\\');

        // Префиксы \\?\ и \\.\ снимаются для отображения; сканер добавляет \\?\ сам (ToExtendedPath).
        if (s.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) || s.StartsWith(@"\\.\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            s = @"\\" + s[8..];
        }
        else if (s.StartsWith(@"\\?\", StringComparison.Ordinal) || s.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            s = s[4..];
            if (!IsDriveRooted(s) && !(s.Length == 2 && IsDriveLetter(s)))
            {
                return Fail(PathInputError.Unsupported);
            }
        }

        if (s.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return NormalizeUnc(s);
        }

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

    /// <summary>Внутренняя форма для Win32 API: <c>\\?\D:\…</c> или <c>\\?\UNC\server\share\…</c>.</summary>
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
        error = ResolveDots(segments);
        if (error != PathInputError.None)
        {
            return Fail(error);
        }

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

        return allowDotSegments ? ResolveDots(segments) : PathInputError.None;
    }

    /// <summary>Лексическое разрешение «.» и «..» (выше корня не поднимаемся).</summary>
    private static PathInputError ResolveDots(List<string> segments)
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
        return PathInputError.None;
    }

    private static bool IsDriveLetter(string s) => char.IsAsciiLetter(s[0]) && s[1] == ':';

    private static bool IsDriveRooted(string s) => s.Length >= 3 && IsDriveLetter(s) && s[2] == '\\';

    /// <summary>Схема URI: буква, затем ≥ 1 символов [A-Za-z0-9+.-], затем ':' (одна буква + ':' — это диск).</summary>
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
