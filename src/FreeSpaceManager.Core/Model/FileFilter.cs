namespace FreeSpaceManager.Core.Model;

/// <summary>File filter for queries: extension id (<see cref="FileTree.GetExtensionId"/>) and FILE_ATTRIBUTE_*.</summary>
public delegate bool FileFilter(int extensionId, uint attributes);
