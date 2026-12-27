using System.IO;
using System.Text.Json;
using Boardy.Models;

namespace Boardy.Services;

public sealed class SettingsService
{
    public static string AppDataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Boardy");

    private static string SettingsPath => Path.Combine(AppDataFolder, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (settings != null)
                {
                    if (settings.Shortcuts.Count == 0)
                        settings.Shortcuts = AppSettings.DefaultShortcuts();
                    return settings;
                }
            }
        }
        catch { }
        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(AppDataFolder);
            var tmp = SettingsPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(tmp, SettingsPath, true);
        }
        catch { }
    }

    public void AddRecentBoard(AppSettings settings, string path, string title, BoardStyleId style)
    {
        settings.RecentBoards.RemoveAll(r => string.Equals(r.FilePath, path, StringComparison.OrdinalIgnoreCase));
        settings.RecentBoards.Insert(0, new RecentBoardEntry
        {
            FilePath = path,
            Title = title,
            StyleId = style,
            LastOpenedUtc = DateTime.UtcNow
        });
        if (settings.RecentBoards.Count > 12)
            settings.RecentBoards.RemoveRange(12, settings.RecentBoards.Count - 12);
        Save(settings);
    }
}
