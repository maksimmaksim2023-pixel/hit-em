using System.IO;
using System.Text.Json;
using RhythmGame.Models;

namespace RhythmGame.Storage;

public class ScoreStore
{
    private static string StorePath => Path.Combine(SongLibrary.AppDataDir, "records.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public List<ScoreEntry> Load()
    {
        try
        {
            if (!File.Exists(StorePath))
                return new List<ScoreEntry>();
            return JsonSerializer.Deserialize<List<ScoreEntry>>(File.ReadAllText(StorePath), JsonOptions)
                   ?? new List<ScoreEntry>();
        }
        catch (Exception)
        {
            return new List<ScoreEntry>();
        }
    }

    public void Add(ScoreEntry entry)
    {
        var entries = Load();
        entries.Add(entry);
        Directory.CreateDirectory(SongLibrary.AppDataDir);
        File.WriteAllText(StorePath, JsonSerializer.Serialize(entries, JsonOptions));
    }

    public List<ScoreEntry> GetTopForSong(string songTitle, int count = 10)
    {
        return Load()
            .Where(e => e.SongTitle == songTitle)
            .OrderByDescending(e => e.Score)
            .Take(count)
            .ToList();
    }

    public List<ScoreEntry> GetTop(int count = 50)
    {
        return Load()
            .OrderByDescending(e => e.Score)
            .Take(count)
            .ToList();
    }
}
