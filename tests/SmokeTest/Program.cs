using RhythmGame.Audio;
using RhythmGame.Game;
using RhythmGame.Models;

// Дымовой тест ключевой логики без запуска GUI.
// Запуск: dotnet run --project tests/SmokeTest

int failures = 0;

void Check(bool condition, string name)
{
    Console.WriteLine((condition ? "[OK]   " : "[FAIL] ") + name);
    if (!condition) failures++;
}

// --- Режим диагностики: dotnet run --project tests/SmokeTest -- analyze <путь к mp3> ---
if (args.Length >= 2 && args[0] == "analyze" && args[1] == "edges")
{
    // analyze edges <mp3> — первые/последние вокальные ноты после обрезки краёв
    var bm = BeatmapGenerator.Generate(args[2], "edges", BeatmapGenerator.GenerationDifficulty.Extreme);
    var vocal = bm.Notes.Where(n => n.Lane == 2).OrderBy(n => n.TimeMs).ToList();
    Console.WriteLine($"вокальных нот: {vocal.Count}, длительность битмапа {bm.Notes.Max(n => n.TimeMs)} мс");
    Console.WriteLine("первые: " + string.Join(", ", vocal.Take(8).Select(n => n.TimeMs)));
    Console.WriteLine("последние: " + string.Join(", ", vocal.TakeLast(8).Select(n => n.TimeMs)));
    return 0;
}
if (args.Length >= 2 && args[0] == "analyze" && args[1] == "pcm")
{
    // dotnet run --project tests/SmokeTest -- analyze pcm <mp3> <out.raw> — дамп моно-сэмплов float32
    float[] pSamples = AudioDecoder.DecodeToMono(args[2]);
    var bytes = new byte[pSamples.Length * 4];
    Buffer.BlockCopy(pSamples, 0, bytes, 0, bytes.Length);
    File.WriteAllBytes(args[3], bytes);
    Console.WriteLine($"pcm: {pSamples.Length} сэмплов {AudioDecoder.AnalysisSampleRate} Гц → {args[3]}");
    return 0;
}
if (args.Length >= 2 && args[0] == "analyze" && args[1] == "frames")
{
    // dotnet run --project tests/SmokeTest -- analyze frames <mp3> <fromMs> <toMs>
    float[] fSamples = AudioDecoder.DecodeToMono(args[2]);
    OnsetDetector.VocalFrameDump(fSamples, AudioDecoder.AnalysisSampleRate,
        int.Parse(args[3]), int.Parse(args[4]), Console.Out);
    return 0;
}
if (args.Length >= 2 && args[0] == "analyze")
{
    float[] aSamples = AudioDecoder.DecodeToMono(args[1]);
    Console.WriteLine($"анализ: {args[1]}, сэмплов {aSamples.Length}");
    if (args.Length >= 3 && args[2] == "vocaldiag")
        OnsetDetector.VocalDiagnostics(aSamples, AudioDecoder.AnalysisSampleRate, Console.Out);
    foreach (var (name, k, gap) in new[] { ("Normal", 1.7, 260), ("Extreme", 1.15, 90) })
    {
        var det = OnsetDetector.Detect(aSamples, AudioDecoder.AnalysisSampleRate, k, gap);
        int withSustain = det.Count(o => o.SustainMs >= OnsetDetector.MinSustainMs);
        Console.WriteLine($"{name}: атак {det.Count}, с протяжённостью {withSustain}");        foreach (var g in det.GroupBy(o => o.Band).OrderBy(g => g.Key))
            Console.WriteLine($"  полоса {g.Key}: {g.Count()} атак, удержаний {g.Count(o => o.SustainMs >= OnsetDetector.MinSustainMs)}, " +
                $"sustain макс {g.Max(o => o.SustainMs)} мс");
    }
    var bm = BeatmapGenerator.Generate(args[1], "diag", BeatmapGenerator.GenerationDifficulty.Normal);
    Console.WriteLine($"битмап Normal: нот {bm.Notes.Count}, удержаний {bm.Notes.Count(n => n.IsHold)}");
    Console.WriteLine($"  удержания по полосам: {string.Join(", ", bm.Notes.Where(n => n.IsHold).GroupBy(n => n.Lane).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"))}");
    // Плотность в секунду — сверяем с механикой Fortnite Festival (~2,5–3/с на эксперте)
    double seconds = aSamples.Length / (double)AudioDecoder.AnalysisSampleRate;
    foreach (var (gname, gdiff) in new[]
             {
                 ("Normal", BeatmapGenerator.GenerationDifficulty.Normal),
                 ("Extreme", BeatmapGenerator.GenerationDifficulty.Extreme)
             })
    {
        var gb = BeatmapGenerator.Generate(args[1], gname, gdiff);
        Console.WriteLine($"{gname}: нот {gb.Notes.Count} ({gb.Notes.Count / seconds:F1}/с), удержаний {gb.Notes.Count(n => n.IsHold)}");
        Console.WriteLine($"  по полосам: {string.Join(", ", gb.Notes.GroupBy(n => n.Lane).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"))}");
    }
    return 0;
}

string songsDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
    "src", "RhythmGame", "Songs");
songsDir = Path.GetFullPath(songsDir);
string demo1Map = Path.Combine(songsDir, "demo1", "beatmap.json");
string demo1Audio = Path.Combine(songsDir, "demo1", "audio.wav");
string demo2Map = Path.Combine(songsDir, "demo2", "beatmap.json");

// --- Тест 1: загрузка битмапов ---
var map1 = Beatmap.Load(demo1Map);
var map2 = Beatmap.Load(demo2Map);
Check(map1.Notes.Count > 100, $"demo1 загружен, нот: {map1.Notes.Count}");
Check(map2.Notes.Count > 100, $"demo2 загружен, нот: {map2.Notes.Count}");
Check(map1.Notes.All(n => n.Lane is >= 0 and <= 3), "demo1: дорожки в пределах 0..3");
Check(map1.Notes.Zip(map1.Notes.Skip(1)).All(p => p.First.TimeMs <= p.Second.TimeMs),
    "demo1: ноты отсортированы по времени");
Check(map2.Notes.Any(n => n.IsHold), "demo2: есть ноты-удержания");
Check(map1.Notes[0].TimeMs >= 1500, "demo1: первая нота не раньше 1,5 с (вступление)");

// --- Тест 2: игровой движок — идеальное прохождение ---
var engine = new GameEngine(map1);
const long step = 8; // мс на кадр
long durationMs = map1.Notes[^1].EndTimeMs + 3000;

// заранее разложим нажатия по времени
var presses = new Dictionary<long, List<(int lane, int holdMs)>>();
foreach (var n in map1.Notes)
{
    long t = ((long)n.TimeMs / step) * step;
    if (!presses.TryGetValue(t, out var list)) presses[t] = list = new();
    list.Add((n.Lane, n.DurationMs));
}

for (long pos = 0; pos <= durationMs; pos += step)
{
    engine.Update(pos, durationMs);
    if (presses.TryGetValue(pos, out var list))
        foreach (var (lane, holdMs) in list)
        {
            engine.KeyDown(lane, pos);
            if (holdMs == 0)
                engine.KeyUp(lane, pos);
        }
    // отпускаем удержания в конце
    foreach (var n in engine.Notes)
        if (n.State == NoteState.Holding && pos >= n.Data.EndTimeMs)
            engine.KeyUp(n.Data.Lane, pos);

    if (engine.IsFinished) break;
}
Check(engine.IsFinished, "движок: игра завершилась");
Check(engine.CountMiss == 0, $"движок: идеальная игра без промахов (промахов: {engine.CountMiss})");
Check(engine.Score > 0, $"движок: очки начислены ({engine.Score})");
Check(engine.Accuracy > 99.0, $"движок: точность {engine.Accuracy:F1}%");
Check(engine.BoostCharge == GameEngine.BoostChargeMax,
    $"буст: заряд накоплен и ждёт кнопки ({engine.BoostCharge}/{GameEngine.BoostChargeMax})");
Check(engine.BoostActivations == 0, "буст: без нажатия кнопки не активируется");

// --- Тест 3: движок — все ноты пропущены ---
var engine2 = new GameEngine(map1);
for (long pos = 0; pos <= durationMs; pos += step)
{
    engine2.Update(pos, durationMs);
    if (engine2.IsFinished) break;
}
Check(engine2.IsFinished, "движок: игра доиграна до конца при полном бездействии");
Check(engine2.CountMiss == map1.Notes.Count,
    $"движок: все ноты пропущены ({engine2.CountMiss} из {map1.Notes.Count})");
Check(engine2.Score == 0, "движок: очков нет при бездействии");

// --- Тест 3b: фильтр уровней сложности ---
var easy = NoteFilter.Apply(map1.Notes, PlayDifficulty.Easy);
Check(easy.Count > 20 && easy.Count < map1.Notes.Count,
    $"фильтр: лёгкий уровень разрежает ноты ({easy.Count} из {map1.Notes.Count})");
Check(easy.All(n => !n.IsHold), "фильтр: на лёгком уровне нет удержаний");
var normal = NoteFilter.Apply(map1.Notes, PlayDifficulty.Normal);
Check(easy.Count < normal.Count && normal.Count <= map1.Notes.Count,
    $"фильтр: сложности различаются (лёгкая {easy.Count}, нормальная {normal.Count}, максимум {map1.Notes.Count})");
{
    // на нормальном уровне зазор в каждой дорожке не меньше 400 мс
    bool gapOk = normal.GroupBy(n => n.Lane).All(g =>
        g.OrderBy(n => n.TimeMs).Aggregate((prev: (Note?)null, ok: true), (acc, n) =>
            (n, acc.ok && (acc.prev == null || n.TimeMs - acc.prev.TimeMs >= 400))).ok);
    Check(gapOk, "фильтр: на нормальном уровне зазор в дорожке >= 400 мс");
}

// --- Тест 3б-2: экстремальная сложность — пять дорожек ---
var extreme = NoteFilter.Apply(map1.Notes, PlayDifficulty.Extreme);
Check(extreme.Count == map1.Notes.Count(n => n.Lane == 2),
    "экстремальная: все ноты вокальной партии сохранены");
Check(extreme.All(n => n.Lane is >= 0 and <= 4), "экстремальная: дорожки в пределах 0..4");
Check(NoteFilter.LaneCount(PlayDifficulty.Extreme) == 5 && NoteFilter.LaneCount(PlayDifficulty.Normal) == 4,
    "экстремальная: пять дорожек, остальные — четыре");

// --- Тест 3б-3: движок с пятью дорожками ---
{
    var map5 = new Beatmap
    {
        Title = "5 lanes",
        Notes = Enumerable.Range(0, 10)
            .Select(i => new Note { TimeMs = 2000 + i * 300, Lane = i % 5 })
            .ToList()
    };
    var eng5 = new GameEngine(map5, laneCount: 5);
    long t0 = 2000;
    eng5.Update(t0, 60000);
    eng5.KeyDown(0, t0); eng5.KeyUp(0, t0);   // нота 0 — дорожка 0
    eng5.KeyDown(4, t0 + 1200); eng5.KeyUp(4, t0 + 1200); // нота 4 — дорожка 4
    eng5.Update(t0 + 1300, 60000);
    Check(eng5.CountPerfect == 2, $"экстремальная: пятая клавиша работает (идеальных: {eng5.CountPerfect})");
}

// --- Тест 3б-4: на экстремальной за инструмент заняты все пять клавиш ---
{
    foreach (var inst in new[] { PlayInstrument.Vocal, PlayInstrument.Lead })
    {
        int sourceLane = inst == PlayInstrument.Vocal ? 2 : 3;
        var instMap = new Beatmap
        {
            Title = "instrument lanes",
            Notes = Enumerable.Range(0, 40)
                .Select(i => new Note
                {
                    TimeMs = 1000 + i * 220,
                    Lane = sourceLane,
                    SubLane = i % 5
                })
                .ToList()
        };
        var lanes = NoteFilter.Apply(instMap.Notes, PlayDifficulty.Extreme, inst)
            .Select(n => n.Lane).Distinct().OrderBy(l => l).ToList();
        Check(lanes.Count == 5 && lanes.SequenceEqual(new[] { 0, 1, 2, 3, 4 }),
            $"экстремальная: за инструмент «{NoteFilter.ToRussian(inst)}» заняты все 5 клавиш ({string.Join(",", lanes)})");
    }
}

// --- Тест 3в: выбор инструмента ---
var vocalNorm = NoteFilter.Apply(map1.Notes, PlayDifficulty.Normal, PlayInstrument.Vocal);
int vocalSource = map1.Notes.Count(n => n.Lane == 2);
Check(vocalNorm.Count == vocalSource,
    $"инструмент: вокал берёт ноты своей полосы ({vocalNorm.Count} из {vocalSource})");
Check(vocalNorm.All(n => n.Lane is >= 0 and <= 3), "инструмент: ноты разложены по дорожкам 0..3");
var leadNorm = NoteFilter.Apply(map1.Notes, PlayDifficulty.Normal, PlayInstrument.Lead);
Check(vocalNorm.Count != leadNorm.Count ||
      vocalNorm.Select(n => n.TimeMs).Except(leadNorm.Select(n => n.TimeMs)).Any(),
    "инструмент: у разных инструментов разные последовательности");

// --- Тест 3в-2: подхват соседних полос в длинных провалах (не для вокала) ---
{
    var gapMap = new Beatmap
    {
        Title = "gaps",
        Notes = Enumerable.Range(0, 30).Select(i => new Note
        {
            // первая и последняя ноты — барабаны, середина — бас/лид
            TimeMs = i == 0 ? 1000 : i == 29 ? 30000 : 5000 + i * 800,
            Lane = i == 0 || i == 29 ? 0 : 1 + i % 2,
            SubLane = i % 5
        }).ToList()
    };
    var gapLead = NoteFilter.Apply(gapMap.Notes, PlayDifficulty.Extreme, PlayInstrument.Lead);
    int filled = gapLead.Count(n => n.TimeMs > 2000 && n.TimeMs < 29000);
    Check(gapLead.Any(n => n.TimeMs > 2000 && n.TimeMs < 29000),
        $"инструмент: провалы подхватываются соседними полосами (в провале {filled} нот)");
    Check(gapLead.Count >= 20, $"инструмент: лид не пустует на длинном отрезке ({gapLead.Count} нот)");

    // Вокал — только голос: чужих нот быть не должно
    var vocalMap = new Beatmap
    {
        Title = "vocal purity",
        Notes = Enumerable.Range(0, 20).Select(i => new Note
        {
            TimeMs = 1000 + i * 1000,
            Lane = i % 2 == 0 ? 2 : 1, // вокал и бас через секунду
            SubLane = i % 5
        }).ToList()
    };
    var vocal = NoteFilter.Apply(vocalMap.Notes, PlayDifficulty.Extreme, PlayInstrument.Vocal);
    Check(vocal.Count == 10 && vocal.All(n => n.TimeMs % 2000 == 1000),
        $"инструмент: вокал берёт только свою полосу, без чужих нот ({vocal.Count} из 10)");
}

// --- Тест 3г: буст ---
var engineBoost = new GameEngine(map1);
Check(engineBoost.Notes.Count(n => n.IsBoostNote) > 10,
    $"буст: буст-ноты размечены ({engineBoost.Notes.Count(n => n.IsBoostNote)})");

// --- Тест 3д: буст активируется отдельной кнопкой ---
{
    var boostMap = new Beatmap
    {
        Title = "boost",
        Notes = Enumerable.Range(0, 24)
            .Select(i => new Note { TimeMs = 2000 + i * 300, Lane = i % 4 })
            .ToList()
    };
    var eng = new GameEngine(boostMap);
    bool earlyRejected = true;
    bool activated = false;
    for (int i = 0; i < 24; i++)
    {
        long t = 2000 + i * 300L;
        eng.Update(t, 60000);
        eng.KeyDown(i % 4, t);
        eng.KeyUp(i % 4, t);
        if (i == 12 && eng.TryActivateBoost())
            earlyRejected = false; // заряд ещё не полный — не должно сработать
        if (i == 20)
            activated = eng.TryActivateBoost() && eng.BoostActive; // заряд полон (ноты 4, 12, 20)
    }
    Check(earlyRejected, "буст: без полного заряда кнопка не срабатывает");
    Check(activated, "буст: активируется кнопкой при полном заряде");
    Check(eng.BoostActivations == 1, $"буст: ровно одна активация ({eng.BoostActivations})");
}

// --- Тест 4: генерация битмапа из аудио (повышенная сложность) ---
var generated = BeatmapGenerator.Generate(demo1Audio, "Тест генерации",
    BeatmapGenerator.GenerationDifficulty.Normal);
Check(generated.Notes.Count > 80, $"генератор: нот создано {generated.Notes.Count}");
Check(generated.Notes.All(n => n.Lane is >= 0 and <= 3), "генератор: дорожки 0..3");
Check(generated.Notes.Select(n => n.Lane).Distinct().Count() == 4,
    $"генератор: ноты у всех инструментов (по дорожкам: {string.Join(", ", generated.Notes.GroupBy(n => n.Lane).OrderBy(g => g.Key).Select(g => g.Count()))})");
Check(generated.Notes.Any(n => n.IsHold),
    $"генератор: есть удержания по протяжённости звука ({generated.Notes.Count(n => n.IsHold)})");

// --- Тест 4б: плотность по сложностям генерации ---
var genExtreme = BeatmapGenerator.Generate(demo1Audio, "Плотность",
    BeatmapGenerator.GenerationDifficulty.Extreme);
Check(genExtreme.Notes.Count > generated.Notes.Count,
    $"плотность: нормальная {generated.Notes.Count} < экстремальная {genExtreme.Notes.Count}");
Check(genExtreme.Notes.All(n => n.Lane is >= 0 and <= 3), "плотность: дорожки 0..3");
Check(genExtreme.Notes.Select(n => n.Lane).Distinct().Count() == 4,
    "плотность: все инструменты представлены");

// --- Тест 5: корреляция сгенерированных нот с эталонными ---
// для каждой эталонной ноты ищем сгенерированную в радиусе 60 мс
int matched = 0;
foreach (var n in map1.Notes.Take(150))
{
    if (generated.Notes.Any(g => Math.Abs(g.TimeMs - n.TimeMs) <= 60))
        matched++;
}
double ratio = (double)matched / Math.Min(150, map1.Notes.Count);
Check(ratio > 0.6, $"генератор: совпадение с эталоном {ratio:P0} ({matched}/150)");

// --- Тест 6: детектор атак напрямую ---
var samples = AudioDecoder.DecodeToMono(demo1Audio);
var onsets = OnsetDetector.Detect(samples, AudioDecoder.AnalysisSampleRate, 1.5, 150);
Check(onsets.Count > 80, $"детектор: найдено атак {onsets.Count}");

Console.WriteLine();
Console.WriteLine(failures == 0 ? "ВСЕ ТЕСТЫ ПРОШЛИ" : $"ПРОВАЛЕНО: {failures}");
return failures == 0 ? 0 : 1;
