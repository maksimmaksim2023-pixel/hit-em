using System.IO;
using System.Text.Json;

namespace RhythmGame.Models;

public class Beatmap
{
    public string Title { get; set; } = "Без названия";

    public int Version { get; set; } = 1;

    public string Difficulty { get; set; } = "Нормальная";

    public string AudioFile { get; set; } = "audio.wav";

    public List<Note> Notes { get; set; } = new();

    public bool ReanalysisFailed { get; set; }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static Beatmap Load(string path)
    {
        var map = JsonSerializer.Deserialize<Beatmap>(File.ReadAllText(path), JsonOptions)
                  ?? throw new InvalidDataException("Файл битмапа повреждён или пуст.");
        map.Notes.Sort((a, b) => a.TimeMs.CompareTo(b.TimeMs));
        return map;
    }

    public void Save(string path)
    {
        Notes.Sort((a, b) => a.TimeMs.CompareTo(b.TimeMs));
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }
}
