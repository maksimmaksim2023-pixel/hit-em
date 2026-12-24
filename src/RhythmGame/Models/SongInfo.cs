namespace RhythmGame.Models;

public class SongInfo
{
    public required string FolderPath { get; init; }
    public required string BeatmapPath { get; init; }
    public required string AudioPath { get; init; }
    public required Beatmap Map { get; set; }

    public bool IsBuiltIn { get; init; }

    public string Title => Map.Title;
    public string Difficulty => Map.Difficulty;
    public int NoteCount => Map.Notes.Count;

    // Сложность в подписи не указываем: игрок выбирает её отдельно
    // (чип селектора внизу экрана), а мастер-карта одна на все уровни
    public override string ToString() =>
        $"{Title}, нот: {NoteCount}" + (IsBuiltIn ? "" : " (своя)");
}
