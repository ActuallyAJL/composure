using System.Windows;
using System.Windows.Media;

namespace CorrespondenceHub.App.Theming;

public enum AppAccent { Blue, Green, Purple, Orange, Teal }

/// <summary>
/// Swaps the app's themed resource brushes at runtime. XAML references these via
/// {DynamicResource Key}, so reassigning a key updates everything live.
/// </summary>
public static class ThemeManager
{
    public static readonly string[] FontChoices =
        { "Segoe UI", "Calibri", "Verdana", "Georgia", "Consolas", "Times New Roman" };

    public static Color AccentColor(AppAccent a) => a switch
    {
        AppAccent.Green => Hex("#1E7E34"),
        AppAccent.Purple => Hex("#6F42C1"),
        AppAccent.Orange => Hex("#E8590C"),
        AppAccent.Teal => Hex("#0CA678"),
        _ => Hex("#1F6FEB"),
    };

    public static void Apply(bool dark, AppAccent accent, string fontFamily)
    {
        var r = Application.Current.Resources;
        var ac = AccentColor(accent);

        if (dark)
        {
            Set(r, "WindowBg", "#1E1E1E");
            Set(r, "PanelBg", "#252526");
            Set(r, "ComposerBg", "#2A2A2B");
            Set(r, "PreparedBg", "#2E2A20");
            Set(r, "TextPrimary", "#E8E8E8");
            Set(r, "TextMuted", "#9AA0A6");
            Set(r, "Divider", "#3A3A3C");
            Set(r, "UsageBarBg", "#121212");
        }
        else
        {
            Set(r, "WindowBg", "#FFFFFF");
            Set(r, "PanelBg", "#FAFAFA");
            Set(r, "ComposerBg", "#F7F8FA");
            Set(r, "PreparedBg", "#FFFDF5");
            Set(r, "TextPrimary", "#202124");
            Set(r, "TextMuted", "#777777");
            Set(r, "Divider", "#E8EAED");
            Set(r, "UsageBarBg", "#2B2B2B");
        }

        r["Accent"] = Brush(ac);
        r["HeaderBar"] = Brush(ac);
        r["AppFont"] = new FontFamily(fontFamily);
    }

    private static void Set(ResourceDictionary r, string key, string hex) => r[key] = Brush(Hex(hex));

    private static SolidColorBrush Brush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex)!;
}
