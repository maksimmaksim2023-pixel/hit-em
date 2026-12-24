namespace RhythmGame.Models;

public class Note
{
    public int TimeMs { get; set; }

    public int Lane { get; set; }

    public int DurationMs { get; set; }

    public int SubLane { get; set; } = -1;

    public int EndTimeMs => TimeMs + DurationMs;

    public bool IsHold => DurationMs > 0;

    public Note Clone() => new Note
    {
        TimeMs = TimeMs,
        Lane = Lane,
        DurationMs = DurationMs,
        SubLane = SubLane
    };
}
