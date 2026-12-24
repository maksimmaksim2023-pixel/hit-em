using RhythmGame.Models;

namespace RhythmGame.Game;

public enum PlayDifficulty
{
    Easy,
    Normal,
    Extreme
}

public enum PlayInstrument
{
    Vocal,
    Lead
}

public static class NoteFilter
{
    private static int SourceLane(PlayInstrument instrument) => instrument switch
    {
        PlayInstrument.Vocal => 2,
        _ => 3 // лид
    };

    private const int EasyMinGapMs = 750;

    private const int NormalMinGapMs = 400;

    private const int ChordGapMs = 120;

    public static List<Note> Apply(IEnumerable<Note> notes, PlayDifficulty difficulty,
        PlayInstrument instrument = PlayInstrument.Vocal)
    {
        var query = notes.OrderBy(n => n.TimeMs).ToList();
        int sourceLane = SourceLane(instrument);

        // Выбор инструмента: оставляем ноты его полосы и раскладываем по 4 дорожкам
        // по высоте звука (SubLane), чтобы мелодия «ходила» по дорожкам,
        // а не крутилась по кругу; для старых битмапов — псевдослучайный разброс.
        // Высота (SubLane 0..4) определяет дорожку полностью детерминированно:
        // повтор фрагмента даёт тот же расклад нот по клавишам. На дорожках
        // с 4 клавишами две верхние высоты делят крайнюю правую клавишу
        var own = query.Where(n => n.Lane == sourceLane)
                     .Select(n => new Note
                     {
                         TimeMs = n.TimeMs,
                         Lane = n.SubLane is >= 0 and <= 4
                             ? Math.Min(n.SubLane, 3)
                             : (int)((n.TimeMs * 2654435761L >> 16) & 3),
                         DurationMs = n.DurationMs,
                         SubLane = n.SubLane
                     })
                     .ToList();
        // Длинных провалов быть не должно: пока своя партия молчит,
        // дорожку держат акценты соседних полос — как в Fortnite Festival,
        // где выбранный инструмент подхватывает ведущую линию. Исключение —
        // вокал: там только голос, иначе в вокал лезут ноты лида
        if (instrument == PlayInstrument.Vocal)
        {
            query = own;
        }
        else
        {
            int maxGap = difficulty switch
            {
                PlayDifficulty.Easy => 1400,
                PlayDifficulty.Normal => 1100,
                _ => 700
            };
            var donors = query.Where(n => n.Lane != sourceLane)
                .Select(n => new Note
                {
                    TimeMs = n.TimeMs,
                    Lane = n.SubLane is >= 0 and <= 4
                        ? Math.Min(n.SubLane, 3)
                        : (int)((n.TimeMs * 2654435761L >> 16) & 3),
                    DurationMs = n.DurationMs,
                    SubLane = n.SubLane
                })
                .OrderBy(n => n.TimeMs)
                .ToList();
            query = FillGaps(own, donors, maxGap);
        }

        var result = difficulty switch
        {
            // Экстремальный: все ноты без разреживания, пять дорожек —
            // дорожка вычисляется из полосы и высоты звука (низы слева, верхи справа)
            PlayDifficulty.Extreme => query.Select(n => new Note
            {
                TimeMs = n.TimeMs,
                Lane = ExtremeLane(n, instrumentMode: true),
                DurationMs = n.DurationMs,
                SubLane = n.SubLane
            }).ToList(),
            // Нормальный: разреживаем до 400 мс на дорожку, убираем аккорды
            PlayDifficulty.Normal => Thin(query, NormalMinGapMs, removeChords: true, keepHolds: true),
            // Лёгкий: сильно разреживаем, убираем аккорды и удержания
            _ => Thin(query, EasyMinGapMs, removeChords: true, keepHolds: false)
        };

        // Пол зазора на дорожку, как в Fortnite Festival: стримы должны читаться,
        // но ноты не выкидываются зря — экстрим держит плотность флоу
        int floor = difficulty switch
        {
            PlayDifficulty.Easy => 500,
            PlayDifficulty.Normal => 400,
            _ => 260
        };
        return EnforceLaneFloor(result, floor);
    }

    private static List<Note> FillGaps(List<Note> own, List<Note> donors, int maxGapMs)
    {
        const int fillStepMs = 500;
        var result = own.OrderBy(n => n.TimeMs).ToList();
        if (result.Count == 0)
            return donors.Where((d, i) => i == 0 || d.TimeMs - donors[i - 1].TimeMs >= fillStepMs)
                         .ToList();

        for (int i = 0; i <= result.Count; i++)
        {
            long gapStart = i == 0 ? long.MinValue : result[i - 1].TimeMs + result[i - 1].DurationMs;
            long gapEnd = i == result.Count ? long.MaxValue : result[i].TimeMs;
            if (gapEnd - gapStart <= maxGapMs)
                continue;
            long cursor = i == 0 ? 0 : gapStart + maxGapMs / 2;
            long limit = i == result.Count ? long.MaxValue : gapEnd - maxGapMs / 3;
            foreach (var d in donors)
            {
                if (d.TimeMs < cursor) continue;
                if (d.TimeMs >= limit) break;
                result.Add(new Note
                {
                    TimeMs = d.TimeMs,
                    Lane = d.Lane,
                    DurationMs = d.DurationMs,
                    SubLane = d.SubLane
                });
                cursor = d.TimeMs + fillStepMs;
            }
        }
        return result.OrderBy(n => n.TimeMs).ToList();
    }

    private static List<Note> EnforceLaneFloor(List<Note> notes, int minGapMs)
    {
        var lastTime = new Dictionary<int, long>();
        var result = new List<Note>(notes.Count);
        foreach (var note in notes.OrderBy(n => n.TimeMs))
        {
            if (lastTime.TryGetValue(note.Lane, out long prev) &&
                note.TimeMs - prev < minGapMs)
                continue;
            lastTime[note.Lane] = note.TimeMs;
            result.Add(note);
        }
        return result;
    }

    private static int ExtremeLane(Note note, bool instrumentMode)
    {
        if (instrumentMode)
        {
            // 5 высот — на 5 клавиш: высота полностью определяет клавишу,
            // повтор фрагмента даёт тот же расклад нот (старые карты: 0..3)
            return note.SubLane is >= 0 and <= 4 ? note.SubLane : 2;
        }
        int sub = note.SubLane is >= 0 and <= 4 ? note.SubLane : 2;
        int combined = note.Lane * 5 + sub; // 0..19 по частоте (в старых 0..15)
        return Math.Min(4, (combined * 4 + 2) / 19);
    }

    private static List<Note> Thin(List<Note> notes, int minGapMs, bool removeChords, bool keepHolds)
    {
        var result = new List<Note>();
        var lastTime = new long[4];
        for (int i = 0; i < 4; i++)
            lastTime[i] = long.MinValue;
        long lastAnyTime = long.MinValue;

        foreach (var note in notes)
        {
            // Проверка зазора только если ноты уже были (иначе переполнение long)
            if (lastTime[note.Lane] > long.MinValue &&
                note.TimeMs - lastTime[note.Lane] < minGapMs)
                continue;
            if (removeChords && lastAnyTime > long.MinValue &&
                note.TimeMs - lastAnyTime < ChordGapMs)
                continue;

            lastTime[note.Lane] = note.TimeMs;
            lastAnyTime = note.TimeMs;
            result.Add(new Note
            {
                TimeMs = note.TimeMs,
                Lane = note.Lane,
                DurationMs = keepHolds ? note.DurationMs : 0
            });
        }
        return result;
    }

    public static string ToRussian(PlayDifficulty difficulty) => difficulty switch
    {
        PlayDifficulty.Easy => "Лёгкая",
        PlayDifficulty.Normal => "Нормальная",
        PlayDifficulty.Extreme => "Экстремальная",
        _ => ""
    };

    public static int LaneCount(PlayDifficulty difficulty) =>
        difficulty == PlayDifficulty.Extreme ? 5 : 4;

    public static string ToRussian(PlayInstrument instrument) => instrument switch
    {
        PlayInstrument.Vocal => "Вокал",
        PlayInstrument.Lead => "Лид",
        _ => ""
    };
}
