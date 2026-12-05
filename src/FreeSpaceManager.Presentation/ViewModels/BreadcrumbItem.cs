using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary><c>BreadcrumbBar</c> item: an ancestor of the focus.</summary>
public sealed record BreadcrumbItem(NodeId Id, string Name)
{
    public override string ToString() => Name;
}
