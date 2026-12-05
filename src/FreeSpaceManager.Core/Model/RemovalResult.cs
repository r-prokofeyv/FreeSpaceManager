using System.Runtime.InteropServices;

namespace FreeSpaceManager.Core.Model;

/// <summary>Result of <see cref="FileTree.RemoveSubtrees"/>: removed subtrees and the decrease of the root totals.</summary>
/// <param name="Removed">Number of removed subtrees (nested and invalid ids are not counted).</param>
/// <param name="Logical">Logical size by which the root decreased.</param>
/// <param name="Allocated">"On disk" size by which the root decreased (0 for a file whose hard links remain, FR-ACT-09).</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct RemovalResult(int Removed, long Logical, long Allocated);
