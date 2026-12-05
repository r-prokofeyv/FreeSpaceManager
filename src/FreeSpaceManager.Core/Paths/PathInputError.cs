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
