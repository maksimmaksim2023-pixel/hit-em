namespace RhythmGame.Game;

public enum HitResult
{
    None,
    Perfect,
    Great,
    Good,
    Miss
}

public static class Judge
{
    public const int PerfectWindowMs = 60;

    public const int GreatWindowMs = 120;

    public const int GoodWindowMs = 180;

    public static int ScoreFor(HitResult result) => result switch
    {
        HitResult.Perfect => 300,
        HitResult.Great => 150,
        HitResult.Good => 50,
        _ => 0
    };

    public static HitResult Evaluate(long deltaMs)
    {
        long abs = Math.Abs(deltaMs);
        if (abs <= PerfectWindowMs) return HitResult.Perfect;
        if (abs <= GreatWindowMs) return HitResult.Great;
        if (abs <= GoodWindowMs) return HitResult.Good;
        return HitResult.Miss;
    }

    public static string ToRussian(HitResult result) => result switch
    {
        HitResult.Perfect => "ИДЕАЛЬНО",
        HitResult.Great => "ОТЛИЧНО",
        HitResult.Good => "ХОРОШО",
        HitResult.Miss => "ПРОМАХ",
        _ => ""
    };
}
