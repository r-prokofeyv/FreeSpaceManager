namespace FreeSpaceManager.Presentation;

/// <summary>Which of the app's languages the whole UI uses (ARC-14, FR-SET-01, NFR-L10N-01).</summary>
public static class UiLanguage
{
    /// <summary>The language when the Windows list has none of the app's.</summary>
    public const string Fallback = "en-US";

    /// <summary>The environment variable that picks the language for checks, before the Windows list (ARC-14).</summary>
    public const string OverrideVariable = "FSM_UI_LANGUAGE";

    /// <summary>The languages of <c>Strings/*/Resources.resw</c>.</summary>
    public static IReadOnlyList<string> Supported { get; } = [Fallback, "ru-RU", "uk-UA", "fr-FR", "de-DE"];

    /// <summary>
    /// The first language of the Windows list (most preferred first) that the app has, matched by the language alone
    /// ("ru-UA" takes ru-RU), otherwise <see cref="Fallback"/>. An <paramref name="overrideLanguage"/> the app has wins;
    /// any other value is ignored.
    /// </summary>
    public static string Choose(IReadOnlyList<string> windowsLanguages, string? overrideLanguage = null)
    {
        ArgumentNullException.ThrowIfNull(windowsLanguages);
        if (!string.IsNullOrWhiteSpace(overrideLanguage) && Find(overrideLanguage.Trim()) is { } forced)
        {
            return forced;
        }

        foreach (string tag in windowsLanguages)
        {
            if (Find(tag) is { } match)
            {
                return match;
            }
        }

        return Fallback;
    }

    private static string? Find(string tag)
    {
        string language = PrimarySubtag(tag);
        return Supported.FirstOrDefault(s => string.Equals(PrimarySubtag(s), language, StringComparison.OrdinalIgnoreCase));
    }

    private static string PrimarySubtag(string tag)
    {
        int dash = tag.IndexOf('-', StringComparison.Ordinal);
        return dash < 0 ? tag : tag[..dash];
    }
}
