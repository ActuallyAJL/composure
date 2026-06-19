using System.Windows;
using CorrespondenceHub.Core.Models;
using Microsoft.Web.WebView2.Core;

namespace CorrespondenceHub.App;

/// <summary>A single email opened in its own window (double-click from the list).</summary>
public partial class MessageWindow : Window
{
    private readonly EmailContent _content;

    public MessageWindow(EmailContent content)
    {
        InitializeComponent();
        _content = content;
        Title = string.IsNullOrWhiteSpace(content.Subject) ? "Message" : content.Subject;
        SubjectText.Text = Title;
        MetaText.Text = $"From: {content.SenderName}    To: {content.To}    {content.ReceivedTime:dddd, MMM d, yyyy h:mm tt}";
        Loaded += async (_, __) => await RenderAsync();
    }

    private async System.Threading.Tasks.Task RenderAsync()
    {
        var options = new CoreWebView2EnvironmentOptions("--disable-features=WebContentsForceDark");
        var env = await CoreWebView2Environment.CreateAsync(null, null, options);
        await BodyView.EnsureCoreWebView2Async(env);
        try { BodyView.CoreWebView2.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Light; } catch { }

        var s = BodyView.CoreWebView2.Settings;
        s.IsScriptEnabled = false;
        s.AreHostObjectsAllowed = false;
        s.IsWebMessageEnabled = false;
        s.AreDefaultContextMenusEnabled = false;
        s.IsStatusBarEnabled = false;

        BodyView.CoreWebView2.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        BodyView.CoreWebView2.WebResourceRequested += (_, args) =>
        {
            var uri = args.Request.Uri ?? "";
            if (uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                args.Response = BodyView.CoreWebView2.Environment
                    .CreateWebResourceResponse(null, 204, "No Content", "");
            }
        };

        var html = !string.IsNullOrWhiteSpace(_content.Html)
            ? _content.Html
            : "<html><head><meta charset='utf-8'></head><body style='font-family:Segoe UI,Arial,sans-serif;padding:18px'>"
              + "<pre style='white-space:pre-wrap'>" + System.Net.WebUtility.HtmlEncode(_content.PlainText) + "</pre></body></html>";
        try { BodyView.CoreWebView2.NavigateToString(html); }
        catch { BodyView.CoreWebView2.NavigateToString("<html><body>(This message is too large to preview.)</body></html>"); }
    }
}
