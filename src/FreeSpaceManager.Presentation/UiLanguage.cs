namespace FreeSpaceManager.Presentation;

/// <summary>Which of the app's languages the whole UI uses (ARC-14, FR-SET-01).</summary>
public static class UiLanguage
{
    /// <summary>The language when the Windows list has none of the app's.</summary>
    public const string Fallback = "en-US";

    /// <summary>The languages of <c>Strings/*/Resources.resw</c>.</summary>
    private static readonly string[] Supported = [Fallback, "ru-RU"];

    /// <summary>
    /// The first language of the Windows list (most preferred first) that the app has, matched by the language alone
    /// ("ru-UA" takes ru-RU), otherwise <see cref="Fallback"/>.
    /// </summary>
    public static string Choose(IReadOnlyList<string> windowsLanguages)
    {
        ArgumentNullException.ThrowIfNull(windowsLanguages);
        foreach (string tag in windowsLanguages)
        {
            string language = PrimarySubtag(tag);
            string? match = Array.Find(Supported, s => string.Equals(PrimarySubtag(s), language, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }
        }

        return Fallback;
    }

    private static string PrimarySubtag(string tag)
    {
        int dash = tag.IndexOf('-', StringComparison.Ordinal);
        return dash < 0 ? tag : tag[..dash];
    }
}
