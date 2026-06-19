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
        var (entryId, storeId) = DefaultInboxId();
        return GetMessages(entryId, storeId, count);
    }

    /// <summary>EntryID/StoreID of the default Inbox (for the initial folder selection).</summary>
    public (string entryId, string storeId) DefaultInboxId()
    {
        EnsureConnected();
        dynamic inbox = _ns!.GetDefaultFolder(OlFolderInbox);
        try { return (SafeStr(() => (string)inbox.EntryID), SafeStr(() => (string)inbox.StoreID)); }
        finally { Release(inbox); }
    }

    /// <summary>The N most recent messages in an arbitrary folder, newest first.</summary>
    public IReadOnlyList<EmailSummary> GetMessages(string entryId, string storeId, int count = 100)
    {
        EnsureConnected();
        dynamic folder = string.IsNullOrEmpty(storeId)
            ? _ns!.GetFolderFromID(entryId)
            : _ns!.GetFolderFromID(entryId, storeId);
        dynamic items = folder.Items;
        try { items.Sort("[ReceivedTime]", true); } catch { /* some folders lack ReceivedTime */ }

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

    /// <summary>Builds the mail-folder tree across all stores (mailboxes), with unread counts.</summary>
    public IReadOnlyList<FolderNode> GetFolderTree()
    {
        EnsureConnected();
        var roots = new List<FolderNode>();
        foreach (dynamic store in _ns!.Folders)
        {
            try { var n = BuildFolder(store, 0, isStore: true); if (n != null) roots.Add(n); }
            catch { /* skip a store we can't read */ }
            finally { Release(store); }
        }
        return roots;
    }

    private FolderNode? BuildFolder(dynamic folder, int depth, bool isStore = false)
    {
        var node = new FolderNode
        {
            Name = SafeStr(() => (string)folder.Name),
            EntryId = SafeStr(() => (string)folder.EntryID),
            StoreId = SafeStr(() => (string)folder.StoreID),
            Unread = SafeInt(() => (int)folder.UnReadItemCount),
            IsStore = isStore,
        };
        int defType = SafeInt(() => (int)folder.DefaultItemType, -1);

        if (depth < 6)
        {
            foreach (dynamic sub in folder.Folders)
            {
                try { var c = BuildFolder(sub, depth + 1); if (c != null) node.Children.Add(c); }
                catch { /* skip */ }
                finally { Release(sub); }
            }
        }

        // Keep stores, mail folders (DefaultItemType 0 = olMailItem), and anything with mail descendants.
        return (isStore || defType == 0 || node.Children.Count > 0) ? node : null;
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
    private static int SafeInt(Func<int> f, int dflt = 0) { try { return f(); } catch { return dflt; } }
    private static DateTime SafeDate(Func<DateTime> f) { try { return f(); } catch { return default; } }
    private static void Release(object o) { try { if (o is not null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); } catch { } }
}
