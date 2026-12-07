using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary><c>BreadcrumbBar</c> item: an ancestor of the focus, or the focus itself.</summary>
/// <param name="Id">Node of the folder; <see cref="NodeId.None"/> — a folder above the scanned one.</param>
/// <param name="Name">Folder name.</param>
/// <param name="ScanPath">For a folder above the scanned one, which has no node: its path, to open it by a scan.</param>
public sealed record BreadcrumbItem(NodeId Id, string Name, string? ScanPath = null)
{
    public override string ToString() => Name;
}
