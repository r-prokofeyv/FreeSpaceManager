using System.Runtime.InteropServices;

namespace FreeSpaceManager.Core.Model;

/// <summary>
/// Stable reference to a <see cref="FileTree"/> node (ARC-05, ADR-016): slot index + generation.
/// The reference is invalid if the slot has been freed (generation changed).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct NodeId(int Index, int Generation)
{
    /// <summary>No node.</summary>
    public static NodeId None { get; } = new(-1, -1);

    public bool IsNone => Index < 0;

    public override string ToString() => IsNone ? "None" : $"#{Index}.{Generation}";
}
