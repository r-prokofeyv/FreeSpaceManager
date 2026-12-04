using System.Reflection;

namespace FreeSpaceManager.Core;

/// <summary>General application info (version from Directory.Build.props).</summary>
public static class AppInfo
{
    public const string ProductName = "FreeSpaceManager";

    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "0.0.0";
}
