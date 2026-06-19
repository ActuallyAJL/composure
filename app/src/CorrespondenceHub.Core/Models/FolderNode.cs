namespace CorrespondenceHub.Core.Models;

/// <summary>A mail folder (or store root) in the Outlook folder tree.</summary>
public sealed class FolderNode
{
    public string Name { get; init; } = "";
    public string EntryId { get; init; } = "";
    public string StoreId { get; init; } = "";
    public int Unread { get; init; }
    public bool IsStore { get; init; }
    public List<FolderNode> Children { get; } = new();

    /// <summary>Folder name with an unread badge (stores don't show a badge).</summary>
    public string Display => Unread > 0 && !IsStore ? $"{Name}  ({Unread})" : Name;
}
