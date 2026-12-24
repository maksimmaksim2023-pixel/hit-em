using System.IO;
using System.Text.Json;

namespace RhythmGame.Storage;

public class Settings
{
    public int VolumePercent { get; set; } = 80;

    public int TargetFps { get; set; } = 120;

    public int AudioOffsetMs { get; set; } = 90;

    public bool ShowFps { get; set; } = true;

    public double NoteSpeed { get; set; } = 1.0;

    public int SelectedDifficultyIndex { get; set; } = 1;

    public int SelectedInstrumentIndex { get; set; } = 0;
}

public static class SettingsStore
{
    private static string StorePath =>
        Path.Combine(SongLibrary.AppDataDir, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static Settings? _current;

    public static Settings Current => _current ??= Load();

    public static Settings Load()
    {
        try
        {
            if (File.Exists(StorePath))
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(StorePath));
                if (s != null) return s;
            }
        }
        catch (Exception)
        {
            // Повреждённый файл настроек заменяем настройками по умолчанию
        }
        return new Settings();
    }

    public static void Save()
    {
        Directory.CreateDirectory(SongLibrary.AppDataDir);
        File.WriteAllText(StorePath, JsonSerializer.Serialize(Current, JsonOptions));
    }
}
