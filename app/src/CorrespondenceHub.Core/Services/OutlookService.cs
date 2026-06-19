using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using CorrespondenceHub.Core.Models;

namespace CorrespondenceHub.Core.Services;

/// <summary>
/// Reads the local Outlook mailbox via late-bound COM (no PIA, no tenant consent).
/// Requires classic Outlook to be installed and running/signed in.
/// </summary>
public sealed class OutlookService
{
    private const int OlFolderInbox = 6; // OlDefaultFolders.olFolderInbox
    private dynamic? _app;
    private dynamic? _ns;

    private void EnsureConnected()
    {
        if (_app != null) return;
        var t = Type.GetTypeFromProgID("Outlook.Application")
            ?? throw new InvalidOperationException("Outlook is not installed (Outlook.Application COM class not found).");
        _app = Activator.CreateInstance(t)
            ?? throw new InvalidOperationException("Could not start or attach to Outlook.");
        _ns = _app!.GetNamespace("MAPI");
    }

    /// <summary>The N most recent Inbox messages, newest first.</summary>
    public IReadOnlyList<EmailSummary> GetRecentInbox(int count = 100)
    {
        EnsureConnected();
        dynamic inbox = _ns!.GetDefaultFolder(OlFolderInbox);
        dynamic items = inbox.Items;
        try { items.Sort("[ReceivedTime]", true); } catch { /* best effort */ }

        var list = new List<EmailSummary>(count);
        foreach (dynamic item in items)
        {
            try
            {
                string cls = SafeStr(() => (string)item.MessageClass);
                if (!cls.StartsWith("IPM.Note", StringComparison.OrdinalIgnoreCase)) continue;

                list.Add(new EmailSummary
                {
                    EntryId = SafeStr(() => (string)item.EntryID),
                    SenderName = SafeStr(() => (string)item.SenderName),
                    Subject = SafeStr(() => (string)item.Subject),
                    ReceivedTime = SafeDate(() => (DateTime)item.ReceivedTime),
                    Preview = MakePreview(SafeStr(() => (string)item.Body)),
                    Unread = SafeBool(() => (bool)item.UnRead),
                });
                if (list.Count >= count) break;
            }
            catch { /* skip a problematic item */ }
            finally { Release(item); }
        }
        return list;
    }

    /// <summary>Full content for one message, by Outlook EntryID.</summary>
    public EmailContent GetContent(string entryId)
    {
        EnsureConnected();
        dynamic item = _ns!.GetItemFromID(entryId);
        try
        {
            return new EmailContent
            {
                Subject = SafeStr(() => (string)item.Subject),
                SenderName = SafeStr(() => (string)item.SenderName),
                To = SafeStr(() => (string)item.To),
                ReceivedTime = SafeDate(() => (DateTime)item.ReceivedTime),
                Html = SafeStr(() => (string)item.HTMLBody),
                PlainText = SafeStr(() => (string)item.Body),
            };
        }
        finally { Release(item); }
    }

    /// <summary>
    /// Replies to the given message (sender only) with the prepared body and sends it
    /// via Outlook. The prepared text is placed above the quoted original. Returns the
    /// recipient string for confirmation/UX.
    /// </summary>
    public string SendReply(string entryId, string bodyText)
    {
        EnsureConnected();
        dynamic original = _ns!.GetItemFromID(entryId);
        try
        {
            dynamic reply = original.Reply();
            string prepared = "<div style=\"font-family:Segoe UI,Arial,sans-serif;font-size:11pt;color:#202124\">"
                + HtmlFromText(bodyText) + "</div>";
            string quoted = SafeStr(() => (string)reply.HTMLBody);
            reply.HTMLBody = prepared + quoted;
            string recipients = SafeStr(() => (string)reply.To);
            reply.Send();
            return string.IsNullOrWhiteSpace(recipients) ? "(recipient)" : recipients;
        }
        finally { Release(original); }
    }

    private static string HtmlFromText(string text) =>
        System.Net.WebUtility.HtmlEncode(text ?? "").Replace("\r\n", "\n").Replace("\n", "<br>");

    private static string MakePreview(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "";
        var s = Regex.Replace(body, @"\s+", " ").Trim();
        return s.Length <= 140 ? s : s[..140] + "…";
    }

    private static string SafeStr(Func<string> f) { try { return f() ?? ""; } catch { return ""; } }
    private static bool SafeBool(Func<bool> f) { try { return f(); } catch { return false; } }
    private static DateTime SafeDate(Func<DateTime> f) { try { return f(); } catch { return default; } }
    private static void Release(object o) { try { if (o is not null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); } catch { } }
}
