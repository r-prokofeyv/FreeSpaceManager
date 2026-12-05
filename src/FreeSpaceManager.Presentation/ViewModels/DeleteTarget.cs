using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Object to delete: the node and its path taken when the command started.</summary>
internal readonly record struct DeleteTarget(NodeId Id, string Path);
