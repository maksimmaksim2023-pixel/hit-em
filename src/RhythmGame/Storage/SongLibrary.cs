using System.IO;
using RhythmGame.Audio;
using RhythmGame.Models;

namespace RhythmGame.Storage;

public class SongLibrary
{
    public static string BuiltInSongsDir => Path.Combine(AppContext.BaseDirectory, "Songs");

    public static string AppDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RhythmGame");

    public static string UserSongsDir => Path.Combine(AppDataDir, "Songs");

    public List<SongInfo> LoadSongs()
    {
        var songs = new List<SongInfo>();
        ScanDirectory(BuiltInSongsDir, isBuiltIn: true, songs);
        ScanDirectory(UserSongsDir, isBuiltIn: false, songs);
        return songs;
    }

    private static void ScanDirectory(string root, bool isBuiltIn, List<SongInfo> songs)
    {
        if (!Directory.Exists(root))
            return;

        foreach (var folder in Directory.GetDirectories(root))
        {
            string beatmapPath = Path.Combine(folder, "beatmap.json");
            if (!File.Exists(beatmapPath))
                continue;
            try
            {
                var map = Beatmap.Load(beatmapPath);
                string audioPath = Path.Combine(folder, map.AudioFile);
                if (!File.Exists(audioPath))
                    continue;
                songs.Add(new SongInfo
                {
                    FolderPath = folder,
                    BeatmapPath = beatmapPath,
                    AudioPath = audioPath,
                    Map = map,
                    IsBuiltIn = isBuiltIn
                });
            }
            catch (Exception)
            {
                // Повреждённую композицию пропускаем, чтобы не ронять всю библиотеку
            }
        }
    }

    public async Task<SongInfo> ImportMp3Async(string mp3Path, string title,
        BeatmapGenerator.GenerationDifficulty difficulty, IProgress<double>? progress = null)
    {
        if (!File.Exists(mp3Path))
            throw new FileNotFoundException("Файл мелодии не найден.", mp3Path);

        // Генерация выполняется в фоновом потоке, чтобы интерфейс не «замерзал».
        // Всегда максимальная плотность: сохранённый битмап — мастер-карта,
        // а уровень сложности применяется при старте игры через NoteFilter.
        // Тогда смена «экстрим ↔ нормальная» не требует переимпорта трека.
        var map = await Task.Run(() => BeatmapGenerator.Generate(mp3Path, title,
            BeatmapGenerator.GenerationDifficulty.Extreme, progress));

        if (map.Notes.Count < 8)
            throw new InvalidOperationException(
                "В выбранной мелодии найдено слишком мало ритмических акцентов. Попробуйте другую композицию или сложность.");

        Directory.CreateDirectory(UserSongsDir);
        string folderName = MakeSafeFolderName(title);
        string folder = Path.Combine(UserSongsDir, folderName);

        // Если папка занята — добавляем номер
        int suffix = 2;
        while (Directory.Exists(folder))
            folder = Path.Combine(UserSongsDir, $"{folderName}_{suffix++}");

        Directory.CreateDirectory(folder);
        string audioDest = Path.Combine(folder, "audio.mp3");
        File.Copy(mp3Path, audioDest);

        map.AudioFile = "audio.mp3";
        string beatmapPath = Path.Combine(folder, "beatmap.json");
        map.Save(beatmapPath);

        return new SongInfo
        {
            FolderPath = folder,
            BeatmapPath = beatmapPath,
            AudioPath = audioDest,
            Map = map,
            IsBuiltIn = false
        };
    }

    private static string MakeSafeFolderName(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "Композиция" : name.Trim();
    }

    public void DeleteSong(SongInfo song)
    {
        if (song.IsBuiltIn)
            throw new InvalidOperationException("Встроенные композиции удалять нельзя.");
        if (Directory.Exists(song.FolderPath))
            Directory.Delete(song.FolderPath, recursive: true);
    }

    public static bool IsOutdated(SongInfo song) =>
        !song.IsBuiltIn && song.Map.Version < BeatmapGenerator.CurrentVersion &&
        !song.Map.ReanalysisFailed;

    public async Task<bool> UpgradeAsync(SongInfo song, IProgress<double>? progress = null)
    {
        if (!IsOutdated(song))
            return false;
        try
        {
            // Мастер-карта — всегда максимальной плотности, сложность
            // применяется при запуске игры (NoteFilter)
            var map = await Task.Run(() => BeatmapGenerator.Generate(
                song.AudioPath, song.Map.Title,
                BeatmapGenerator.GenerationDifficulty.Extreme, progress));
            if (map.Notes.Count < 8)
            {
                MarkReanalysisFailed(song);
                return false;
            }
            map.AudioFile = song.Map.AudioFile;
            map.Save(song.BeatmapPath);
            song.Map = map;
            return true;
        }
        catch (Exception)
        {
            // Не удалось переанализировать — помечаем карту, чтобы при
            // следующем входе в меню переанализ не запускался по кругу
            MarkReanalysisFailed(song);
            return false;
        }
    }

    private static void MarkReanalysisFailed(SongInfo song)
    {
        try
        {
            song.Map.ReanalysisFailed = true;
            song.Map.Save(song.BeatmapPath);
        }
        catch (Exception)
        {
            // Не удалось сохранить пометку — останется только в памяти
        }
    }
}
