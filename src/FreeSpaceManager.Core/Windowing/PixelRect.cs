using System.Runtime.InteropServices;

namespace FreeSpaceManager.Core.Windowing;

/// <summary>Rectangle in physical desktop pixels.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    public PixelRect Intersect(PixelRect other)
    {
        int x = Math.Max(X, other.X);
        int y = Math.Max(Y, other.Y);
        int r = Math.Min(Right, other.Right);
        int b = Math.Min(Bottom, other.Bottom);
        return r <= x || b <= y ? default : new PixelRect(x, y, r - x, b - y);
    }
}
