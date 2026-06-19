using System.IO;
using System.Text.Json;

namespace CorrespondenceHub.App.Theming;

/// <summary>User UI preferences, persisted to %APPDATA%\Composure\settings.json.</summary>
public sealed class AppSettings
{
    public bool Dark { get; set; }
    public string Accent { get; set; } = "Blue";
    public string Font { get; set; } = "Segoe UI";

    public AppAccent AccentEnum =>
        Enum.TryParse<AppAccent>(Accent, true, out var a) ? a : AppAccent.Blue;

    private static string Path0 => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Composure", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(Path0))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path0)) ?? new AppSettings();
        }
        catch { /* fall back to defaults */ }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path0)!);
            File.WriteAllText(Path0, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* non-fatal */ }
    }
}
