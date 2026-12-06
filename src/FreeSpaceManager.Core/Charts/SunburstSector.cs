using System.Runtime.InteropServices;

namespace FreeSpaceManager.Core.Charts;

/// <summary>
/// A segment's place in a transition frame (<see cref="SunburstTransition.Map"/>, FR-VIZ-04): angles in degrees, radii in
/// rings from the center circle (0 — its edge).
/// </summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct SunburstSector(double Start, double Sweep, double Inner, double Outer);
