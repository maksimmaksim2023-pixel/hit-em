using System.IO;
using RhythmGame.Models;

namespace RhythmGame.Audio;

public static class BeatmapGenerator
{
    public const int CurrentVersion = 19;

    public enum GenerationDifficulty
    {
        Easy,
        Normal,
        Extreme
    }

    private const int HoldTailMs = 250;

    private const int HoldRestMs = 450;

    public static Beatmap Generate(string audioPath, string title, GenerationDifficulty difficulty,
        IProgress<double>? progress = null)
    {
        float[] samples = AudioDecoder.DecodeToMono(audioPath);

        // Плотность подобрана под наблюдаемую механику Fortnite Festival.
        // Игра всегда идёт за один инструмент, поэтому плотность считается
        // на партию: на экстремальной вся речь/партия уходит в ноты (реп-флоу
        // ~6–7 слогов в секунду), на остальных уровнях — реже.
        (double thresholdK, int minGapMs) = difficulty switch
        {
            GenerationDifficulty.Easy => (2.6, 800),
            // Экстремальная: почти каждый слог/удар партии — нота;
            // читаемость держится полом зазора дорожки в NoteFilter
            GenerationDifficulty.Extreme => (0.95, 110),
            _ => (2.5, 550)
        };

        var onsets = OnsetDetector.Detect(samples, AudioDecoder.AnalysisSampleRate, thresholdK, minGapMs, progress);

        TrimVocalEdges(onsets);

        // Время следующей атаки в той же целевой дорожке (полоса + высота звука) —
        // чтобы удержание не наехало на следующую ноту. Если мерить по полосе целиком,
        // в плотной музыке ближайшая атака полосы обрезает почти каждое удержание.
        var nextSameLane = new int[onsets.Count];
        var lastIndex = new Dictionary<int, int>();
        for (int i = onsets.Count - 1; i >= 0; i--)
        {
            int key = onsets[i].Band * 8 + onsets[i].SubLane;
            nextSameLane[i] = lastIndex.TryGetValue(key, out var li) ? onsets[li].TimeMs : -1;
            lastIndex[key] = i;
        }

        // Максимальная длина удержания по сложности; на лёгкой удержаний нет
        int maxHoldMs = difficulty switch
        {
            GenerationDifficulty.Extreme => 1600,
            GenerationDifficulty.Normal => 1000,
            _ => 0
        };

        // Минимальная измеренная протяжённость, чтобы стать удержанием.
        // Энергия вокальной полосы внутри фразы почти не падает (голос + хэты),
        // и без порога зажимом становится каждый второй слог — а во время
        // зажима тапы подавлены, и флоу рассыпается. Зажим — только длинная
        // тянутая нота, как в Fortnite Festival
        int minHoldSourceMs = difficulty switch
        {
            GenerationDifficulty.Extreme => 500,
            GenerationDifficulty.Normal => 700,
            _ => int.MaxValue
        };

        var notes = new List<Note>(onsets.Count);

        // Балансировка удержаний, как просит игрок: зажим идёт один и только
        // один — пока он длится, в остальных дорожках тишина, тапы возвращаются
        // после него (зажимать одну клавишу и одновременно долбить другие сложно)
        int nextHoldAllowedMs = 0;
        int tapsResumeMs = 0;

        for (int i = 0; i < onsets.Count; i++)
        {
            // Во время активного удержания других нот нет
            if (onsets[i].TimeMs < tapsResumeMs)
                continue;

            int duration = 0;

            // Удержание ставится там, где звук действительно протяжённый
            // (измерено анализатором), а не случайно
            if (maxHoldMs > 0 && onsets[i].SustainMs >= minHoldSourceMs &&
                onsets[i].TimeMs >= nextHoldAllowedMs)
            {
                duration = Math.Min(onsets[i].SustainMs, maxHoldMs);
                if (nextSameLane[i] > 0)
                    duration = Math.Min(duration, nextSameLane[i] - onsets[i].TimeMs - HoldTailMs);
                if (duration < OnsetDetector.MinSustainMs)
                    duration = 0;
                else
                {
                    nextHoldAllowedMs = onsets[i].TimeMs + duration + HoldRestMs;
                    tapsResumeMs = nextHoldAllowedMs; // тапы — только после зажима
                }
            }

            notes.Add(new Note
            {
                TimeMs = onsets[i].TimeMs,
                Lane = onsets[i].Band,
                DurationMs = duration,
                SubLane = onsets[i].SubLane
            });
        }

        return BuildMap(notes, title, audioPath, difficulty);
    }

    private static void TrimVocalEdges(List<OnsetDetector.Onset> onsets)
    {
        // Вход голоса ищем не по плотности атак (ритмичное синт-арпеджио интро
        // даёт такой же плотный поток, как слоги), а по «живости» сигнала после
        // атаки — SusFlux: средний поток вокальной полосы в ~350 мс после ноты.
        // У затихающего синт-плака он ≈0,1–0,3, у голоса (вибрато, форманты,
        // дыхание шевелят спектр) — 0,5+. Якорь: нота с SusFlux ≥ 0,5, за которой
        // в следующие 2 с есть ещё ≥2 нот с SusFlux ≥ 0,4 — так начинается куплет.
        // Симметрично ищем последний якорь с конца. Если якоря нет — края не трогаем.
        const double anchorSus = 0.5, supportSus = 0.4;
        const int supportSpanMs = 2000, supportCount = 2;

        // Атака самого начала файла (клик декодера, ~0–60 мс) не бывает голосом
        var vocal = onsets
            .Where(o => o.Band == 2 && o.TimeMs >= 60)
            .OrderBy(o => o.TimeMs)
            .ToList();
        if (vocal.Count < supportCount + 1)
            return;

        int? firstMs = null;
        for (int k = 0; k < vocal.Count; k++)
        {
            if (vocal[k].SusFlux < anchorSus) continue;
            int supporters = 0;
            for (int j = k + 1; j < vocal.Count &&
                 vocal[j].TimeMs - vocal[k].TimeMs <= supportSpanMs; j++)
                if (vocal[j].SusFlux >= supportSus) supporters++;
            if (supporters >= supportCount)
            {
                firstMs = vocal[k].TimeMs;
                break;
            }
        }

        int? lastMs = null;
        for (int k = vocal.Count - 1; k >= 0; k--)
        {
            if (vocal[k].SusFlux < anchorSus) continue;
            int supporters = 0;
            for (int j = k - 1; j >= 0 &&
                 vocal[k].TimeMs - vocal[j].TimeMs <= supportSpanMs; j--)
                if (vocal[j].SusFlux >= supportSus) supporters++;
            if (supporters >= supportCount)
            {
                lastMs = vocal[k].TimeMs;
                break;
            }
        }

        if (firstMs is null || lastMs is null || firstMs > lastMs)
            return; // уверенного вокала не нашли — края не режем

        onsets.RemoveAll(o => o.Band == 2 && (o.TimeMs < firstMs || o.TimeMs > lastMs));
    }

    private static Beatmap BuildMap(List<Note> notes, string title, string audioPath,
        GenerationDifficulty difficulty)
    {
        return new Beatmap
        {
            Title = title,
            Version = CurrentVersion,
            Difficulty = difficulty switch
            {
                GenerationDifficulty.Easy => "Лёгкая",
                GenerationDifficulty.Extreme => "Экстремальная",
                _ => "Нормальная"
            },
            AudioFile = Path.GetFileName(audioPath),
            Notes = notes
        };
    }
}
