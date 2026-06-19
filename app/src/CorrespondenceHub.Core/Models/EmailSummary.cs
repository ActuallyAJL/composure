namespace CorrespondenceHub.Core.Models;

/// <summary>Lightweight row for the message list (no full body).</summary>
public sealed class EmailSummary
{
    public string EntryId { get; init; } = "";
    public string SenderName { get; init; } = "";
    public string Subject { get; init; } = "";
    public DateTime ReceivedTime { get; init; }
    public string Preview { get; init; } = "";
    public bool Unread { get; init; }

    public string ReceivedDisplay => ReceivedTime == default ? "" : ReceivedTime.ToString("MMM d, h:mm tt");
}
