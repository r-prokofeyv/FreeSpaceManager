using System.Globalization;
using System.Text;

using Microsoft.Windows.ApplicationModel.Resources;

namespace FreeSpaceManager.App.Services;

/// <summary>Access to strings from .resw (all UI strings live only in resources).</summary>
internal static class Strings
{
    private static readonly ResourceLoader Loader = new();

    public static string Get(string key) => Loader.GetString(key);

    public static string Format(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, CompositeFormat.Parse(Get(key)), args);
}
