namespace FreeSpaceManager.Presentation;

/// <summary>Разбор аргументов (FR-INT-01): <c>FreeSpaceManager.exe [&lt;путь&gt;]</c>.</summary>
/// <param name="Path">Сырой путь (нормализуется по FR-SCAN-02 при запуске скана) или <see langword="null"/>.</param>
/// <param name="IgnoredOptions">Ключи <c>--…</c>: <c>--register-shell</c>/<c>--unregister-shell</c> — I6, пока игнорируются.</param>
public sealed record CommandLine(string? Path, IReadOnlyList<string> IgnoredOptions)
{
    /// <param name="args">Аргументы без имени exe.</param>
    public static CommandLine Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        string? path = null;
        var ignored = new List<string>();
        foreach (string arg in args)
        {
            if (string.IsNullOrWhiteSpace(arg))
            {
                continue;
            }

            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                ignored.Add(arg);
            }
            else
            {
                path ??= arg; // первый путь; Проводник передаёт один (MultiSelectModel=Single, 03 §5.9)
            }
        }

        return new CommandLine(path, ignored);
    }
}
