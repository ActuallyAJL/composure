namespace CorrespondenceHub.Core.Models;

/// <summary>Full content of a single message, loaded on demand.</summary>
public sealed class EmailContent
{
    public string Subject { get; init; } = "";
    public string SenderName { get; init; } = "";
    public string To { get; init; } = "";
    public DateTime ReceivedTime { get; init; }
    public string Html { get; init; } = "";
    public string PlainText { get; init; } = "";
}
