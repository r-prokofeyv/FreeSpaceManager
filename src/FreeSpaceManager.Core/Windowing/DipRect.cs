using System.Runtime.InteropServices;

namespace FreeSpaceManager.Core.Windowing;

/// <summary>Window rectangle in DIP (effective pixels).</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct DipRect(double X, double Y, double Width, double Height)
{
    public bool IsUsable => IsFinite && Width > 0 && Height > 0;

    private bool IsFinite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Width) && double.IsFinite(Height);
}
