using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using CorrespondenceHub.App.Theming;
using CorrespondenceHub.Core;
using CorrespondenceHub.Core.Models;
using CorrespondenceHub.Core.Services;
using Microsoft.Web.WebView2.Core;

namespace CorrespondenceHub.App;

/// <summary>Interaction logic for MainWindow.xaml</summary>
public partial class MainWindow : Window
{
    private readonly OutlookService _outlook = new();
    private readonly SoftenerService _softener = new();
    private readonly UsageService _usage = new();

    private static readonly Brush UsageGray = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A));
    private static readonly Brush UsageWhite = new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0));
    private static readonly Brush UsageRed = new SolidColorBrush(Color.FromRgb(0xFF, 0x5C, 0x5C));
    private EmailContent? _current;
    private string? _currentEntryId;
    private bool _webReady;
    private bool _initTheme;

    public MainWindow()
    {
        InitializeComponent();
    }

    // ---- Dynamic window behavior (no maximize; collapsible panels; monitor-fit) ----

    private const double NavWidth = 210, ListWidth = 380, SplitSize = 5, ComposerHeight = 320;
    private const int GWL_STYLE = -16, WS_MAXIMIZEBOX = 0x10000;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;       // remove the maximize box
        SetWindowLong(hwnd, GWL_STYLE, GetWindowLong(hwnd, GWL_STYLE) & ~WS_MAXIMIZEBOX);
    }

    protected override void OnStateChanged(EventArgs e)
    {
        if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal; // belt & suspenders
        base.OnStateChanged(e);
    }

    private void NavToggle_Click(object sender, RoutedEventArgs e)
    {
        bool show = NavToggle.IsChecked == true;
        NavCol.Width = show ? new GridLength(NavWidth) : new GridLength(0);
        NavSplitterCol.Width = show ? new GridLength(SplitSize) : new GridLength(0);
        NavSplitter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        GrowWidth(show, NavWidth + SplitSize);
    }

    private void ListToggle_Click(object sender, RoutedEventArgs e)
    {
        bool show = ListToggle.IsChecked == true;
        MsgCol.Width = show ? new GridLength(ListWidth) : new GridLength(0);
        MailSplitterCol.Width = show ? new GridLength(SplitSize) : new GridLength(0);
        MailSplitter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        MailListPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        GrowWidth(show, ListWidth + SplitSize);
    }

    private void ReplyToggle_Click(object sender, RoutedEventArgs e)
    {
        bool show = ReplyToggle.IsChecked == true;
        ComposerRow.Height = show ? new GridLength(ComposerHeight) : new GridLength(0);
        ComposerSplitterRow.Height = show ? new GridLength(SplitSize) : new GridLength(0);
        ComposerSplitter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        // grow/shrink the window height; left edge & top stay put unless monitor-fit moves them
        Height += show ? (ComposerHeight + SplitSize) : -(ComposerHeight + SplitSize);
        ClampToMonitor();
    }

    /// <summary>Grows right / shrinks in by a panel's width; left edge stays put (subject to monitor-fit).</summary>
    private void GrowWidth(bool grow, double delta)
    {
        Width += grow ? delta : -delta;
        ClampToMonitor();
    }

    /// <summary>Keep the window within the work area: never cut off, prefer keeping Left fixed,
    /// only shift it (or clamp size) when the window would spill past the monitor edge.</summary>
    private void ClampToMonitor()
    {
        var wa = SystemParameters.WorkArea; // DIPs, primary monitor
        if (Width > wa.Width) Width = wa.Width;
        if (Height > wa.Height) Height = wa.Height;
        if (Left + Width > wa.Right) Left = wa.Right - Width;
        if (Left < wa.Left) Left = wa.Left;
        if (Top + Height > wa.Bottom) Top = wa.Bottom - Height;
        if (Top < wa.Top) Top = wa.Top;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        InitThemeControls();
        await InitWebViewAsync();
        LoadFolders();
        _ = RefreshUsageAsync();
    }

    // ---- Theme & styling ----

    private void InitThemeControls()
    {
        _initTheme = true;
        var s = App.Settings;
        FontCombo.ItemsSource = ThemeManager.FontChoices;
        AccentCombo.ItemsSource = Enum.GetNames(typeof(AppAccent));
        FontCombo.SelectedItem = Array.IndexOf(ThemeManager.FontChoices, s.Font) >= 0 ? s.Font : "Segoe UI";
        AccentCombo.SelectedItem = s.Accent;
        ThemeToggle.Content = s.Dark ? "☀ Light" : "🌙 Dark";
        _initTheme = false;
    }

    private void ApplyAndSave()
    {
        var s = App.Settings;
        ThemeManager.Apply(s.Dark, s.AccentEnum, s.Font);
        s.Save();
    }

    private void ThemeToggle_Click(object sender, RoutedEventArgs e)
    {
        App.Settings.Dark = !App.Settings.Dark;
        ThemeToggle.Content = App.Settings.Dark ? "☀ Light" : "🌙 Dark";
        ApplyAndSave();
    }

    private void FontCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initTheme) return;
        App.Settings.Font = FontCombo.SelectedItem as string ?? "Segoe UI";
        ApplyAndSave();
    }

    private void AccentCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initTheme) return;
        App.Settings.Accent = AccentCombo.SelectedItem as string ?? "Blue";
        ApplyAndSave();
    }

    private async System.Threading.Tasks.Task RefreshUsageAsync()
    {
        try
        {
            var s = await _usage.GetAsync();
            UsageBar.Inlines.Clear();
            AddUsageWindow("5-hour", s.FiveHour, weekly: false);
            UsageBar.Inlines.Add(new Run("          ") { Foreground = UsageGray });
            AddUsageWindow("Weekly", s.Weekly, weekly: true);
        }
        catch
        {
            UsageBar.Inlines.Clear();
            UsageBar.Inlines.Add(new Run("Usage ") { Foreground = UsageGray });
            UsageBar.Inlines.Add(RedQ());
            UsageBar.Inlines.Add(new Run("  (couldn't reach the usage service)") { Foreground = UsageGray });
        }
    }

    private void AddUsageWindow(string label, UsageWindow? w, bool weekly)
    {
        UsageBar.Inlines.Add(new Run($"{label}: ") { Foreground = UsageGray });
        if (w is null) { UsageBar.Inlines.Add(RedQ()); UsageBar.Inlines.Add(new Run(" remaining") { Foreground = UsageGray }); return; }

        UsageBar.Inlines.Add(new Run($"{w.PercentRemaining:0}% ") { Foreground = UsageWhite, FontWeight = FontWeights.SemiBold });
        UsageBar.Inlines.Add(new Run("remaining · resets ") { Foreground = UsageGray });
        if (!w.HasReset) { UsageBar.Inlines.Add(RedQ()); return; }
        string when = weekly
            ? w.ResetsAt.ToLocalTime().ToString("ddd, MMM d")
            : w.ResetsAt.ToLocalTime().ToString("h:mm tt");
        UsageBar.Inlines.Add(new Run(when) { Foreground = UsageWhite });
    }

    private static Run RedQ() => new("?") { Foreground = UsageRed, FontWeight = FontWeights.Bold };

    private async System.Threading.Tasks.Task InitWebViewAsync()
    {
        // Disable Edge's automatic "force dark" so emails render with their true colors.
        var options = new CoreWebView2EnvironmentOptions("--disable-features=WebContentsForceDark");
        var env = await CoreWebView2Environment.CreateAsync(null, null, options);
        await BodyView.EnsureCoreWebView2Async(env);

        try { BodyView.CoreWebView2.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Light; } catch { /* older runtime */ }

        var s = BodyView.CoreWebView2.Settings;
        s.IsScriptEnabled = false;            // emails never run JS
        s.AreHostObjectsAllowed = false;
        s.IsWebMessageEnabled = false;
        s.AreDefaultContextMenusEnabled = false;
        s.IsStatusBarEnabled = false;

        // Privacy/safety: block ALL remote resource loads (tracking pixels, remote images).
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

        _webReady = true;
        BodyView.CoreWebView2.NavigateToString(Shell("Select an email to read it here."));
    }

    // ---- Folders & Outlook/Teams mode ----

    private void LoadFolders()
    {
        try
        {
            FolderTree.ItemsSource = _outlook.GetFolderTree();
            var (entryId, storeId) = _outlook.DefaultInboxId();
            LoadFolderMessages(entryId, storeId, "Inbox");
        }
        catch (Exception ex)
        {
            StatusText.Text = "Could not read Outlook.";
            MessageBox.Show(this,
                ex.Message + "\n\nMake sure classic Outlook is running and signed in.",
                "Composure", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void LoadFolderMessages(string entryId, string storeId, string headerName)
    {
        try
        {
            var items = _outlook.GetMessages(entryId, storeId, 100);
            EmailList.ItemsSource = items;
            ListHeader.Text = headerName;
            StatusText.Text = $"{items.Count} messages.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Couldn't open folder: " + ex.Message;
        }
    }

    private void FolderTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not FolderNode f || string.IsNullOrEmpty(f.EntryId)) return;
        LoadFolderMessages(f.EntryId, f.StoreId, f.Name);
    }

    private void Mode_Changed(object sender, RoutedEventArgs e)
    {
        // May fire during XAML init before all elements exist — guard.
        if (MailListPanel is null || ReadingPane is null || TeamsPane is null || FolderTree is null || MailSplitter is null) return;
        bool teams = TeamsModeBtn.IsChecked == true;
        var mailVis = teams ? Visibility.Collapsed : Visibility.Visible;
        MailListPanel.Visibility = mailVis;
        ReadingPane.Visibility = mailVis;
        MailSplitter.Visibility = mailVis;
        FolderTree.Visibility = mailVis;
        TeamsPane.Visibility = teams ? Visibility.Visible : Visibility.Collapsed;
    }

    private void EmailList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (EmailList.SelectedItem is not EmailSummary sel) return;
        try
        {
            var c = _outlook.GetContent(sel.EntryId);
            _current = c;
            _currentEntryId = sel.EntryId;
            DetailSubject.Text = string.IsNullOrWhiteSpace(c.Subject) ? "(no subject)" : c.Subject;
            DetailMeta.Text = $"From: {c.SenderName}    To: {c.To}    {c.ReceivedTime:dddd, MMM d, yyyy h:mm tt}";
            if (_webReady)
            {
                var html = !string.IsNullOrWhiteSpace(c.Html)
                    ? c.Html
                    : Shell("<pre style='white-space:pre-wrap;font-family:Segoe UI,Arial,sans-serif'>"
                            + System.Net.WebUtility.HtmlEncode(c.PlainText) + "</pre>");
                NavigateSafe(html);
            }
            ResetComposer();
        }
        catch (Exception ex)
        {
            DetailSubject.Text = "(could not open message)";
            DetailMeta.Text = ex.Message;
        }
    }

    private void EmailList_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (EmailList.SelectedItem is not EmailSummary sel || string.IsNullOrEmpty(sel.EntryId)) return;
        try
        {
            var c = _outlook.GetContent(sel.EntryId);
            new MessageWindow(c) { Owner = this }.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Open message", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // SEGREGATION INVARIANT: only text that has been through Claude and lives in ApprovedBox
    // may ever be sent. The raw ReplyInput text is NEVER read by the send path.
    private bool _reviewed;

    private async void ReviewButton_Click(object sender, RoutedEventArgs e)
    {
        var draft = ReplyInput.Text; // raw — cannot be sent
        if (string.IsNullOrWhiteSpace(draft)) { ComposerStatus.Text = "Type a reply first."; return; }

        ReviewButton.IsEnabled = false;
        ComposerStatus.Text = "Reviewing with Claude…";
        try
        {
            string? to = _current?.SenderName;
            string? replyingTo = _current is null
                ? null
                : $"Subject: {_current.Subject}\n\n{Trim(_current.PlainText, 1500)}";

            var result = await _softener.CheckAsync(draft, to, replyingTo);

            RenderDiff(draft, result.Text);
            ApprovedBox.Text = result.Text;            // approved = the post-Claude text only
            _reviewed = true;
            SendButton.IsEnabled = _currentEntryId is not null;

            if (result.IsAcceptable)
            {
                VerdictText.Text = "✓ ACCEPTABLE — your words, unchanged";
                VerdictText.Foreground = new SolidColorBrush(Color.FromRgb(0x1E, 0x7E, 0x34));
            }
            else
            {
                VerdictText.Text = "● REVISED" + (string.IsNullOrWhiteSpace(result.Note) ? "" : " — " + result.Note);
                VerdictText.Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0x86, 0x2B));
            }
            ComposerStatus.Text = $"{Units.Compact(result.TotalTokens)} tokens";
            ComposePanel.Visibility = Visibility.Collapsed;
            ReviewPanel.Visibility = Visibility.Visible;
            _ = RefreshUsageAsync();
        }
        catch (Exception ex)
        {
            ComposerStatus.Text = "Review failed.";
            MessageBox.Show(this, ex.Message, "Softener", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { ReviewButton.IsEnabled = true; }
    }

    private void RenderDiff(string oldText, string newText)
    {
        DiffView.Inlines.Clear();
        var removed = new SolidColorBrush(Color.FromRgb(0xD1, 0x1F, 0x1F));
        var added = new SolidColorBrush(Color.FromRgb(0x1E, 0x7E, 0x34));
        foreach (var seg in TextDiff.Words(oldText, newText))
        {
            var run = new Run(seg.Text);
            switch (seg.Kind)
            {
                case DiffKind.Removed:
                    run.Foreground = removed;
                    run.TextDecorations = TextDecorations.Strikethrough;
                    break;
                case DiffKind.Added:
                    run.Foreground = added;
                    run.FontWeight = FontWeights.SemiBold;
                    break;
                default:
                    run.Foreground = (Brush)FindResource("TextPrimary");
                    break;
            }
            DiffView.Inlines.Add(run);
        }
    }

    private void BackToEditButton_Click(object sender, RoutedEventArgs e)
    {
        _reviewed = false;
        SendButton.IsEnabled = false;
        ReviewPanel.Visibility = Visibility.Collapsed;
        ComposePanel.Visibility = Visibility.Visible;
    }

    private void SendButton_Click(object sender, RoutedEventArgs e)
    {
        // Send ONLY the reviewed, approved text. Never ReplyInput.
        if (!_reviewed || _currentEntryId is null || _current is null) return;
        var approved = ApprovedBox.Text;
        if (string.IsNullOrWhiteSpace(approved)) { ComposerStatus.Text = "Nothing to send."; return; }

        var confirm = MessageBox.Show(this,
            $"Send this approved reply to {_current.SenderName}?\n\nIt will be sent through Outlook now (your Outlook signature is included).",
            "Send reply", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            SendButton.IsEnabled = false;
            var recipients = _outlook.SendReply(_currentEntryId, approved);
            ResetComposer();
            ComposerStatus.Text = $"Sent to {recipients}.";
        }
        catch (Exception ex)
        {
            SendButton.IsEnabled = true;
            MessageBox.Show(this, ex.Message, "Send failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ResetComposer()
    {
        ReplyInput.Clear();
        ApprovedBox.Clear();
        DiffView.Inlines.Clear();
        VerdictText.Text = "";
        ComposerStatus.Text = "";
        _reviewed = false;
        SendButton.IsEnabled = false;
        ReviewPanel.Visibility = Visibility.Collapsed;
        ComposePanel.Visibility = Visibility.Visible;
        ReplyHeader.Text = _current is not null ? $"↩ Reply to {_current.SenderName}" : "↩ Reply";
    }

    private void NavigateSafe(string html)
    {
        try { BodyView.CoreWebView2.NavigateToString(html); }
        catch { BodyView.CoreWebView2.NavigateToString(Shell("(This message is too large to preview here.)")); }
    }

    private static string Trim(string s, int max) =>
        string.IsNullOrEmpty(s) ? "" : (s.Length <= max ? s : s[..max] + "…");

    private static string Shell(string innerHtml) =>
        "<html><head><meta charset='utf-8'></head>" +
        "<body style='font-family:Segoe UI,Arial,sans-serif;color:#202124;padding:18px;margin:0;'>" +
        innerHtml + "</body></html>";
}
