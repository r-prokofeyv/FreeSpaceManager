namespace FreeSpaceManager.Windows.Interop;

/// <summary>Коды ошибок Win32, используемые сканером.</summary>
internal static class Win32Error
{
    public const int Success = 0;
    public const int InvalidFunction = 1;
    public const int FileNotFound = 2;
    public const int PathNotFound = 3;
    public const int AccessDenied = 5;
    public const int NoMoreFiles = 18;
    public const int SharingViolation = 32;
    public const int NotSupported = 50;
    public const int InvalidParameter = 87;
    public const int InvalidLevel = 124;
    public const int Directory = 267;
    public const int Cancelled = 1223;

    /// <summary>Класс информации не поддерживается файловой системой → fallback.</summary>
    public static bool IsUnsupportedClass(int error) =>
        error is InvalidParameter or NotSupported or InvalidLevel or InvalidFunction;
}
