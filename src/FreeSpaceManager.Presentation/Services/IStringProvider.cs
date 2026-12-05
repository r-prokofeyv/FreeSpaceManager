using System.Globalization;

namespace FreeSpaceManager.Presentation.Services;

/// <summary>UI strings from .resw (NFR-L10N-01). Keys use underscores (a dot in a key is an x:Uid property path).</summary>
public interface IStringProvider
{
    /// <summary>UI culture for numbers and dates (NFR-L10N-01).</summary>
    CultureInfo Culture { get; }

    string GetString(string key);

    string Format(string key, params object?[] args);
}
