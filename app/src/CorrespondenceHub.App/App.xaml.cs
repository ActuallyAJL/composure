using System.Windows;
using CorrespondenceHub.App.Theming;

namespace CorrespondenceHub.App;

/// <summary>Interaction logic for App.xaml</summary>
public partial class App : Application
{
    /// <summary>Loaded UI preferences, shared with the main window.</summary>
    public static AppSettings Settings { get; private set; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        Settings = AppSettings.Load();
        // Apply theme before any window is created so {DynamicResource} keys resolve.
        ThemeManager.Apply(Settings.Dark, Settings.AccentEnum, Settings.Font);
        base.OnStartup(e);
    }
}
