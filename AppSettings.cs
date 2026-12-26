using System.IO;
using System.Text.Json;

namespace ScreenCards;

public sealed class AppSettings
{
    public string SaveFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "ScreenCards");

    public string Hotkey { get; set; } = "Ctrl+Alt+S";
    public int AutoCloseSeconds { get; set; }
    public string SaveFormat { get; set; } = "PNG";
    public int ImageQuality { get; set; } = 100;
    public string[] EditorCustomColors { get; set; } = [];
    public bool CardsAlwaysOnTop { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool CheckUpdatesOnStartup { get; set; } = true;
    public string UpdateChannel { get; set; } = AppVersion.Channel;
    public string GitHubRepository { get; set; } = "greener101/ScreenCards";
    public string SkippedUpdateVersion { get; set; } = string.Empty;
    public DateTimeOffset? LastUpdateCheckUtc { get; set; }

    private static readonly string SettingsFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScreenCards");
    private static readonly string SettingsPath = Path.Combine(SettingsFolder, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings();
        }
        catch
        {
            // Invalid settings should not prevent the app from starting.
        }

        return new AppSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(SettingsFolder);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
