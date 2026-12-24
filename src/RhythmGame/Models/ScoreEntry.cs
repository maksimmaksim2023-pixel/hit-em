namespace RhythmGame.Models;

public class ScoreEntry
{
    public string PlayerName { get; set; } = "Игрок";
    public string SongTitle { get; set; } = "";
    public int Score { get; set; }
    public int MaxCombo { get; set; }
    public double Accuracy { get; set; }
    public string Difficulty { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.Now;

    public override string ToString() =>
        $"{PlayerName} — {Score} очков, точность {Accuracy:F1}%, комбо x{MaxCombo} ({Date:dd.MM.yyyy HH:mm})";
}
