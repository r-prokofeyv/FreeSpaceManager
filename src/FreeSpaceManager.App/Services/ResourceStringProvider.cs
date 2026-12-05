using System.Globalization;

using FreeSpaceManager.Presentation.Services;

namespace FreeSpaceManager.App.Services;

/// <summary>Strings from .resw; numbers and dates use the UI culture (NFR-L10N-01).</summary>
internal sealed class ResourceStringProvider : IStringProvider
{
    public CultureInfo Culture => CultureInfo.CurrentUICulture;

    public string GetString(string key) => Strings.Get(key);

    public string Format(string key, params object?[] args) => Strings.Format(key, args);
}
