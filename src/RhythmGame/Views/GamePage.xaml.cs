using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using RhythmGame.Audio;
using RhythmGame.Game;
using RhythmGame.Models;
using RhythmGame.Services;
using RhythmGame.Storage;

namespace RhythmGame.Views;

public partial class GamePage : UserControl
{
    private const int BaseApproachTimeMs = 1800;

    private static readonly Key[] LaneKeys4 = { Key.D, Key.F, Key.J, Key.K };
    private static readonly Key[] LaneKeys5 = { Key.D, Key.F, Key.G, Key.J, Key.K };

    private static readonly string[] LaneKeyNames4 = { "D", "F", "J", "K" };
    private static readonly string[] LaneKeyNames5 = { "D", "F", "G", "J", "K" };

    private static Color LaneColorForKey(string key) => key switch
    {
        "D" => Color.FromRgb(0xFF, 0x47, 0x57), // красная
        "F" => Color.FromRgb(0x35, 0xE0, 0x5A), // зелёная
        "G" => Color.FromRgb(0x3B, 0x9B, 0xFF), // синяя
        "J" => Color.FromRgb(0xFF, 0xD9, 0x3B), // жёлтая
        "K" => Color.FromRgb(0xFF, 0x9F, 0x2E), // оранжевая
        _ => Color.FromRgb(0x00, 0xE5, 0xFF)
    };

    private static readonly Color[] LaneColors = new Color[5];

    // Кисти создаются один раз и замораживаются — это важно для плавности кадров
    private static readonly Brush[] NoteHeadBrushes;
    private static readonly Brush[] NoteStrokeBrushes;
    private static readonly Brush[] TrailBrushes;
    private static readonly Brush[] TrailStrokeBrushes;
    private static readonly Brush[] ReceptorIdleBrushes;
    private static readonly Brush[] ReceptorFlashBrushes;
    private static readonly Brush[] ReceptorStrokeBrushes;
    private static readonly Brush[] SparkBrushes;
    private static readonly Brush BoostBlinkBrush;
    private static readonly Brush HudDimBrush;
    private static readonly Brush HudAccentBrush;

    static GamePage()
    {
        for (int i = 0; i < LaneColors.Length; i++)
            LaneColors[i] = LaneColorForKey(LaneKeyNames5[i]);

        NoteHeadBrushes = new Brush[LaneColors.Length];
        NoteStrokeBrushes = new Brush[LaneColors.Length];
        TrailBrushes = new Brush[LaneColors.Length];
        TrailStrokeBrushes = new Brush[LaneColors.Length];
        ReceptorIdleBrushes = new Brush[LaneColors.Length];
        ReceptorFlashBrushes = new Brush[LaneColors.Length];
        ReceptorStrokeBrushes = new Brush[LaneColors.Length];
        SparkBrushes = new Brush[LaneColors.Length];

        for (int i = 0; i < LaneColors.Length; i++)
        {
            Color c = LaneColors[i];

            // Объёмная «пилюля»: белый блик сверху, цветная сердцевина,
            // затемнение снизу — как клавиши в Fortnite Festival
            var head = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1)
            };
            head.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 0.0));
            head.GradientStops.Add(new GradientStop(
                Color.FromRgb((byte)Math.Min(255, c.R + 90),
                              (byte)Math.Min(255, c.G + 90),
                              (byte)Math.Min(255, c.B + 90)), 0.35));
            head.GradientStops.Add(new GradientStop(c, 0.75));
            head.GradientStops.Add(new GradientStop(
                Color.FromRgb((byte)(c.R * 0.55), (byte)(c.G * 0.55), (byte)(c.B * 0.55)), 1.0));
            head.Freeze();
            NoteHeadBrushes[i] = head;

            var stroke = new SolidColorBrush(c);
            stroke.Freeze();
            NoteStrokeBrushes[i] = stroke;

            // Объёмный трейл удержания: светлый блик сверху, цветная сердцевина,
            // тёмное дно — тот же «пилюльный» стиль, что и у головы ноты
            var trail = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1)
            };
            trail.GradientStops.Add(new GradientStop(
                Color.FromArgb(150, (byte)Math.Min(255, c.R + 110),
                                    (byte)Math.Min(255, c.G + 110),
                                    (byte)Math.Min(255, c.B + 110)), 0.0));
            trail.GradientStops.Add(new GradientStop(
                Color.FromArgb(215, c.R, c.G, c.B), 0.55));
            trail.GradientStops.Add(new GradientStop(
                Color.FromArgb(235, (byte)(c.R * 0.5), (byte)(c.G * 0.5), (byte)(c.B * 0.5)), 1.0));
            trail.Freeze();
            TrailBrushes[i] = trail;

            var trailStroke = new SolidColorBrush(Color.FromArgb(230, c.R, c.G, c.B));
            trailStroke.Freeze();
            TrailStrokeBrushes[i] = trailStroke;

            var idle = new SolidColorBrush(Color.FromArgb(26, c.R, c.G, c.B));
            idle.Freeze();
            ReceptorIdleBrushes[i] = idle;

            var flash = new SolidColorBrush(Color.FromArgb(170, c.R, c.G, c.B));
            flash.Freeze();
            ReceptorFlashBrushes[i] = flash;

            ReceptorStrokeBrushes[i] = stroke;

            var spark = new SolidColorBrush(Color.FromArgb(220, c.R, c.G, c.B));
            spark.Freeze();
            SparkBrushes[i] = spark;
        }

        var blink = new SolidColorBrush(Colors.White);
        blink.Freeze();
        BoostBlinkBrush = blink;

        var dim = new SolidColorBrush(Color.FromRgb(0x7C, 0x9C, 0xBF));
        dim.Freeze();
        HudDimBrush = dim;

        var accent = new SolidColorBrush(Color.FromRgb(0x00, 0xE5, 0xFF));
        accent.Freeze();
        HudAccentBrush = accent;

        var gaugeIdle = new SolidColorBrush(Color.FromArgb(150, 0x7C, 0x4D, 0xFF));
        gaugeIdle.Freeze();
        BoostGaugeIdleBrush = gaugeIdle;

        var gaugeReady = new SolidColorBrush(Color.FromRgb(0xB0, 0x4D, 0xFF));
        gaugeReady.Freeze();
        BoostGaugeReadyBrush = gaugeReady;

        var gaugeActive = new LinearGradientBrush(
            Color.FromRgb(0xB2, 0x66, 0xFF), Color.FromRgb(0x5E, 0x1E, 0x9E),
            new Point(0, 0), new Point(0, 1));
        gaugeActive.Freeze();
        BoostGaugeActiveBrush = gaugeActive;
    }

    private readonly SongInfo _song;
    private readonly PlayDifficulty _difficulty;
    private readonly PlayInstrument _instrument;
    private readonly double _speed;
    private readonly int _approachTimeMs;
    private readonly AudioPlayer _player = new();
    private readonly GameEngine _engine;
    private readonly Settings _settings = SettingsStore.Current;
    private readonly Dictionary<GameEngine.RuntimeNote, FrameworkElement> _visuals = new();
    private readonly HashSet<GameEngine.RuntimeNote> _fading = new();
    private readonly Rectangle[] _receptors;
    private readonly int _laneCount;
    private readonly Key[] _laneKeys;
    private readonly string[] _laneKeyNames;
    // Звуковая волна позади дорожки: радужный переливающийся контур амплитуды
    private Polyline? _waveTop;
    private Polyline? _waveBottom;
    private readonly List<(GradientStop Stop, double Base)> _waveStops = new();
    private double _waveShift;
    private long _lastWavePosMs = -1;
    private int _frameCount;

    // Декор дорожки (сцена, струны, клавиши, шкала буста) перестраивается
    // при смене размера окна — иначе после ресайза/сворачивания элементы
    // остаются на старых координатах и «разрешение» ломается
    private readonly List<UIElement> _decor = new();
    private double _decorW;
    private double _decorH;

    // Шкала буста справа от дорожки (вертикальная, фиолетовая)
    private Rectangle? _boostGaugeFill;
    private double _boostGaugeHeight;
    private double _boostGaugeTop;
    private static readonly Brush BoostGaugeIdleBrush;
    private static readonly Brush BoostGaugeReadyBrush;
    private static readonly Brush BoostGaugeActiveBrush;

    // Искры попаданий
    private class Spark
    {
        public required Ellipse Visual { get; init; }
        public double Vx, Vy, Life;
    }
    private readonly List<Spark> _sparks = new();
    private readonly Random _random = new();

    private bool _paused;
    private bool _ended;
    private bool _renderingAttached;
    private bool _decorCreated;

    // Замер FPS
    private int _fpsFrames;
    private DateTime _fpsWindowStart = DateTime.Now;
    private DateTime _lastFrame = DateTime.Now;

    public GamePage(SongInfo song, PlayDifficulty difficulty, PlayInstrument instrument,
        double speed = 1.0)
    {
        InitializeComponent();
        _song = song;
        _difficulty = difficulty;
        _instrument = instrument;
        _speed = speed;
        _approachTimeMs = (int)(BaseApproachTimeMs / speed);

        // Подгоняем битмап под выбранный уровень сложности и инструмент;
        // ноты сдвигаем на длительность тишины lead-in, которую проигрыватель
        // вшивает в начало звука, — так ноты остаются синхронными с музыкой
        var playMap = new Beatmap
        {
            Title = song.Map.Title,
            Difficulty = NoteFilter.ToRussian(difficulty),
            AudioFile = song.Map.AudioFile,
            Notes = NoteFilter.Apply(song.Map.Notes, difficulty, instrument)
                .Select(n => { n.TimeMs += AudioPlayer.LeadInMs; return n; })
                .ToList()
        };
        _laneCount = NoteFilter.LaneCount(difficulty);
        _laneKeys = _laneCount == 5 ? LaneKeys5 : LaneKeys4;
        _laneKeyNames = _laneCount == 5 ? LaneKeyNames5 : LaneKeyNames4;
        _receptors = new Rectangle[_laneCount];
        _engine = new GameEngine(playMap, _laneCount);
        _engine.NoteJudged += OnNoteJudged;
        _player.PlaybackEnded += OnPlaybackEnded;

        // Короткая пометка режима — иначе длинное название наезжает на FPS/очки
        string diffLetter = difficulty switch
        {
            PlayDifficulty.Easy => "Л",
            PlayDifficulty.Extreme => "Э",
            _ => "Н"
        };
        string instLetter = instrument == PlayInstrument.Lead ? "Л" : "В";
        string speedName = _speed != 1.0 ? $" · {_speed:0.00}×" : "";
        SongTitleText.Text = $"{song.Title} · {diffLetter} · {instLetter}{speedName}";

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        KeyDown += OnKeyDown;
        KeyUp += OnKeyUp;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Focus();
        MenuMusic.Stop(); // фоновая музыка меню не мешает игровому треку
        try
        {
            _player.Load(_song.AudioPath, _instrument);
            _player.Volume = _settings.VolumePercent / 100f;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не удалось загрузить мелодию:\n{ex.Message}",
                "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            MainWindow.NavigateTo(new SongSelectPage());
            return;
        }

        CompositionTarget.Rendering += OnRendering;
        _renderingAttached = true;

        // Автопауза, если игрок переключился на другое окно
        var window = Window.GetWindow(this);
        if (window != null)
            window.Deactivated += OnWindowDeactivated;

        _ = RunCountdownAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_renderingAttached)
        {
            CompositionTarget.Rendering -= OnRendering;
            _renderingAttached = false;
        }
        var window = Window.GetWindow(this);
        if (window != null)
            window.Deactivated -= OnWindowDeactivated;
        _player.Dispose();
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        // Музыка продолжает играть при свёрнутом окне — ставим паузу, чтобы не было промахов
        if (!_paused && !_ended && _player.IsPlaying)
            TogglePause();
    }

    private long SyncedPositionMs => Math.Max(0, _player.PositionMs - _settings.AudioOffsetMs);

    private async Task RunCountdownAsync()
    {
        CountdownText.Visibility = Visibility.Visible;
        for (int i = 3; i >= 1 && !_ended; i--)
        {
            CountdownText.Text = i.ToString();
            // Анимация «впрыгивания» цифры
            CountdownScale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(1.5, 1.0, TimeSpan.FromMilliseconds(500)));
            CountdownScale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(1.5, 1.0, TimeSpan.FromMilliseconds(500)));
            CountdownText.BeginAnimation(OpacityProperty,
                new DoubleAnimation(1, 0.4, TimeSpan.FromMilliseconds(650)));
            await Task.Delay(700);
        }
        CountdownText.Text = "";
        CountdownText.Visibility = Visibility.Collapsed;
        if (!_ended)
            _player.Play(); // музыка стартует с тишины lead-in, ноты подъедут синхронно
    }

    // ------------------------- Кадровый цикл -------------------------

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = DateTime.Now;
        double dt = Math.Min((now - _lastFrame).TotalSeconds, 0.1);
        _lastFrame = now;

        // Замер FPS
        _fpsFrames++;
        double fpsWindow = (now - _fpsWindowStart).TotalSeconds;
        if (fpsWindow >= 0.5)
        {
            if (_settings.ShowFps)
                FpsText.Text = $"{_fpsFrames / fpsWindow:F0} FPS";
            else
                FpsText.Text = "";
            _fpsFrames = 0;
            _fpsWindowStart = now;
        }

        UpdateSparks(dt);
        UpdateWaveform(SyncedPositionMs);

        // Длительность трека: считаем без служебного lead-in тишины
        double playedSec = Math.Max(0, SyncedPositionMs - AudioPlayer.LeadInMs) / 1000.0;
        double totalSec = Math.Max(0, _player.DurationMs - AudioPlayer.LeadInMs) / 1000.0;
        TrackTimeText.Text = $"{(int)playedSec / 60}:{(int)playedSec % 60:00} / {(int)totalSec / 60}:{(int)totalSec % 60:00}";

        if (_paused || _ended)
            return;

        long position = SyncedPositionMs;
        _engine.Update(position, _player.DurationMs);
        UpdateVisuals(position);
        UpdateHud();

        if (_engine.IsFinished && !_ended)
            FinishWithDelay();
    }

    private void UpdateVisuals(long position)
    {
        double width = GameCanvas.ActualWidth;
        double height = GameCanvas.ActualHeight;
        if (width < 10 || height < 10)
            return;

        double laneWidth = Math.Min(width * 0.72, _laneCount == 5 ? 900 : 760) / _laneCount;
        double fieldLeft = (width - laneWidth * _laneCount) / 2;
        double hitLineY = height - Math.Clamp(height * 0.21, 120, 170);
        double noteD = laneWidth * 0.66;

        EnsureLaneDecor(fieldLeft, laneWidth, hitLineY, height, noteD);

        var toRemove = new List<GameEngine.RuntimeNote>();

        foreach (var note in _engine.Notes)
        {
            long timeToHit = note.Data.TimeMs - position;

            // Отplayedнные ноты растворяются с анимацией, как только пересекли
            // линию попадания; дальше их не позиционируем
            bool finished = note.State == NoteState.Completed || note.State == NoteState.Missed;
            if (finished && timeToHit <= 0)
            {
                if (!_fading.Contains(note))
                {
                    _fading.Add(note);
                    if (_visuals.TryGetValue(note, out var fadingVisual))
                        FadeOutNote(fadingVisual, note);
                }
                if (timeToHit < -600)
                    toRemove.Add(note); // страховка, если анимация не отработала
                continue;
            }

            // Создаём визуал только когда нота приближается
            if (timeToHit > _approachTimeMs)
                continue;

            if (!_visuals.TryGetValue(note, out var visual))
            {
                visual = CreateNoteVisual(note.Data);
                _visuals[note] = visual;
                GameCanvas.Children.Add(visual);
            }

            // Псевдо-3D в стиле Fortnite Festival: дорожка уходит к горизонту —
            // ноты съезжаются к центру и уменьшаются по мере приближения
            double horizonY = height * 0.14;
            double centerX = width / 2;
            double a = 1.0 - (double)timeToHit / _approachTimeMs; // 1 — на линии, 0 — горизонт
            double laneCenterHit = fieldLeft + note.Data.Lane * laneWidth + laneWidth / 2;
            double s, headY;
            if (a < 1.0)
            {
                s = 0.28 + 0.72 * Math.Max(a, 0.0);
                headY = horizonY + (hitLineY - horizonY) * Math.Pow(Math.Max(a, 0.0), 0.8);
            }
            else
            {
                // перелет через линию: падает к игроку с постоянной скоростью
                s = 1.0;
                headY = hitLineY + (a - 1.0) * (hitLineY - horizonY);
            }
            double laneCenter = centerX + (laneCenterHit - centerX) * s;
            double noteW = laneWidth * 0.9 * s;
            double noteH = noteD * 0.58 * s;

            if (note.Data.IsHold)
            {
                double tailY = hitLineY - (note.Data.EndTimeMs - position) * hitLineY / _approachTimeMs;
                Canvas.SetLeft(visual, laneCenter - noteW / 2);
                Canvas.SetTop(visual, tailY);
                visual.Width = noteW;
                visual.Height = Math.Max(headY - tailY + noteH, noteH);
                StyleNoteVisual(visual, noteW, noteH);
            }
            else
            {
                Canvas.SetLeft(visual, laneCenter - noteW / 2);
                Canvas.SetTop(visual, headY - noteH / 2);
                visual.Width = noteW;
                visual.Height = noteH;
                StyleNoteVisual(visual, noteW, noteH);
            }

            // ближние ноты поверх дальних
            Canvas.SetZIndex(visual, (int)(a * 100));

            visual.Opacity = note.State == NoteState.Missed ? 0.25 : 1.0;

            // Буст-ноты мигают белым
            if (note.IsBoostNote && note.State == NoteState.Waiting)
            {
                var head = GetHead(visual);
                if (head != null)
                {
                    double pulse = 0.5 + 0.5 * Math.Sin(position * 0.015);
                    head.Stroke = BoostBlinkBrush;
                    head.StrokeThickness = 3.5 + 2.5 * pulse;
                }
            }
        }

        foreach (var note in toRemove)
        {
            // Визуала может не быть, если кадры пропускались (окно было свёрнуто)
            if (_visuals.TryGetValue(note, out var element))
            {
                GameCanvas.Children.Remove(element);
                _visuals.Remove(note);
            }
        }
    }

    private void UpdateWaveform(long positionMs)
    {
        var data = _player.WaveData;
        if (data == null || _waveTop == null || _waveBottom == null)
            return;

        // Перелив — через кадр (~30 Гц), геометрия — не чаще 20 раз в секунду:
        // перерисовка двух длинных ломаных каждый кадр съедает FPS
        if ((_frameCount++ & 1) == 0)
        {
            _waveShift = (_waveShift + 0.0032) % 1.0;
            foreach (var (stop, baseOffset) in _waveStops)
                stop.Offset = (baseOffset + _waveShift) % 1.0;
        }

        long positionRounded = positionMs / 50; // шаг 50 мс
        if (positionRounded == _lastWavePosMs)
            return;
        _lastWavePosMs = positionRounded;

        double width = GameCanvas.ActualWidth;
        double height = GameCanvas.ActualHeight;
        if (width < 10 || height < 10)
            return;

        const int sampleRate = AudioDecoder.AnalysisSampleRate;
        // WaveData не содержит тишину lead-in — сдвигаем позицию обратно
        int center = (int)((positionMs - AudioPlayer.LeadInMs) * sampleRate / 1000L);
        int window = sampleRate; // на экране ±0,5 с сигнала
        const int pointCount = 120;

        double midY = height * 0.5;
        double scale = height * 0.34;
        double waveW = width * 0.9;
        double x0 = (width - waveW) / 2;
        int block = Math.Max(1, window / pointCount / 4);

        var top = new PointCollection(pointCount);
        var bottom = new PointCollection(pointCount);

        for (int i = 0; i < pointCount; i++)
        {
            int idx = center - window / 2 + (int)((long)i * window / pointCount);
            float amp = 0;
            if (idx >= 0 && idx < data.Length)
            {
                float sum = 0;
                int cnt = 0;
                for (int j = 0; j < block && idx + j < data.Length; j++)
                {
                    sum += Math.Abs(data[idx + j]);
                    cnt++;
                }
                amp = cnt > 0 ? sum / cnt : 0;
            }

            double x = x0 + (double)i / (pointCount - 1) * waveW;
            double y = Math.Min(1.0, amp * 3.4) * scale;
            top.Add(new Point(x, midY - y));
            bottom.Add(new Point(x, midY + y));
        }

        _waveTop.Points = top;
        _waveBottom.Points = bottom;
    }

    private void EnsureLaneDecor(double fieldLeft, double laneWidth, double hitLineY,
        double height, double noteD)
    {
        double width = GameCanvas.ActualWidth;
        if (_decorCreated && Math.Abs(width - _decorW) < 2 && Math.Abs(height - _decorH) < 2)
            return;

        // Перестройка: сносим старый декор, рисуем заново на новых координатах
        foreach (var el in _decor)
            GameCanvas.Children.Remove(el);
        _decor.Clear();
        _boostGaugeFill = null;
        _decorCreated = true;
        _decorW = width;
        _decorH = height;

        void AddDecor(UIElement el)
        {
            GameCanvas.Children.Add(el);
            _decor.Add(el);
        }

        // Звуковая волна — самый нижний слой: всё остальное рисуется поверх.
        // Радужный градиент по длине линии, точки которого медленно сдвигаются
        // — получается перелив цветов вдоль волны
        var waveBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0)
        };
        _waveStops.Clear();
        Color[] rainbow =
        {
            Color.FromArgb(120, 0x00, 0xE5, 0xFF), // циан
            Color.FromArgb(120, 0x29, 0x79, 0xFF), // синий
            Color.FromArgb(120, 0x7C, 0x4D, 0xFF), // фиолетовый
            Color.FromArgb(120, 0xC8, 0x4D, 0xFF), // пурпурный
            Color.FromArgb(120, 0xFF, 0x4D, 0xC4), // розовый
            Color.FromArgb(120, 0xFF, 0x5C, 0x5C), // красный
            Color.FromArgb(120, 0xFF, 0x9F, 0x2E), // оранжевый
            Color.FromArgb(120, 0xFF, 0xD9, 0x3B), // жёлтый
            Color.FromArgb(120, 0x35, 0xE0, 0x5A), // зелёный
            Color.FromArgb(120, 0x00, 0xE5, 0xFF)  // замыкание в циан
        };
        for (int i = 0; i < rainbow.Length; i++)
        {
            var stop = new GradientStop(rainbow[i], (double)i / (rainbow.Length - 1));
            waveBrush.GradientStops.Add(stop);
            _waveStops.Add((stop, stop.Offset));
        }
        _waveTop = new Polyline
        {
            Stroke = waveBrush,
            StrokeThickness = 2.5,
            Opacity = 0.9,
            IsHitTestVisible = false
        };
        _waveBottom = new Polyline
        {
            Stroke = waveBrush,
            StrokeThickness = 2.5,
            Opacity = 0.9,
            IsHitTestVisible = false
        };
        AddDecor(_waveTop);
        AddDecor(_waveBottom);

        // «Гриф» в перспективе: трапеция, сходящаяся к горизонту
        double horizonY = height * 0.14;
        double centerX = (fieldLeft + fieldLeft + laneWidth * _laneCount) / 2;
        double topHalf = laneWidth * _laneCount / 2 * 0.28;
        double fieldRight = fieldLeft + laneWidth * _laneCount;
        double neckBottomY = hitLineY + 46;
        var neck = new Polygon
        {
            Fill = new SolidColorBrush(Color.FromArgb(130, 6, 14, 36)),
            Points = new PointCollection
            {
                new(centerX - topHalf, horizonY),
                new(centerX + topHalf, horizonY),
                new(fieldRight, neckBottomY),
                new(fieldLeft, neckBottomY)
            }
        };
        AddDecor(neck);

        // Серая «сцена» под линией попадания. Бока сцены — продолжение
        // боков дорожки (общий наклон), иначе края выпирают клиньями;
        // полупрозрачная обводка связывает сцену и дорожку в одно целое
        double stageT = (height - horizonY) / (neckBottomY - horizonY);
        double stageLeftX = (centerX - topHalf) + stageT * (fieldLeft - (centerX - topHalf));
        double stageRightX = (centerX + topHalf) + stageT * (fieldRight - (centerX + topHalf));
        var stageFill = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1)
        };
        stageFill.GradientStops.Add(new GradientStop(Color.FromArgb(215, 0x3D, 0x4A, 0x66), 0.0));
        stageFill.GradientStops.Add(new GradientStop(Color.FromArgb(235, 0x26, 0x30, 0x47), 1.0));
        var stage = new Polygon
        {
            Fill = stageFill,
            Stroke = new SolidColorBrush(Color.FromArgb(110, 0x9F, 0xB4, 0xD8)),
            StrokeThickness = 2,
            Points = new PointCollection
            {
                new(fieldLeft, neckBottomY),
                new(fieldRight, neckBottomY),
                new(stageRightX, height),
                new(stageLeftX, height)
            }
        };
        AddDecor(stage);

        // Боковые рельсы убраны — раньше торчали за края дорожки и лезли на волну

        double keyW = laneWidth * 0.9, keyH = noteD * 0.62;
        for (int lane = 0; lane < _laneCount; lane++)
        {
            double cx = fieldLeft + lane * laneWidth + laneWidth / 2;
            double cxTop = centerX + (cx - centerX) * 0.28;

            // «Струна» — линия дорожки, сходящаяся к горизонту
            var stringLine = new Line
            {
                X1 = cxTop, Y1 = horizonY,
                X2 = cx, Y2 = hitLineY + 46,
                Stroke = new SolidColorBrush(Color.FromArgb(50,
                    LaneColors[lane].R, LaneColors[lane].G, LaneColors[lane].B)),
                StrokeThickness = 2
            };
            AddDecor(stringLine);

            // Клавиша-пилюля на линии попадания: белый блик сверху,
            // цветная сердцевина, тёмное дно — объёмный стиль FF
            var key = new Rectangle
            {
                Width = keyW,
                Height = keyH,
                RadiusX = keyH / 2,
                RadiusY = keyH / 2,
                Stroke = ReceptorStrokeBrushes[lane],
                StrokeThickness = 4,
                Fill = NoteHeadBrushes[lane],
                RenderTransform = new ScaleTransform(1, 1)
            };
            Canvas.SetLeft(key, cx - keyW / 2);
            Canvas.SetTop(key, hitLineY - keyH / 2);
            Canvas.SetZIndex(key, 500);
            AddDecor(key);
            _receptors[lane] = key;

            // Буква клавиши — белая с тёмной тенью-экструзией (объём)
            var letter = new TextBlock
            {
                Text = _laneKeyNames[lane],
                Foreground = Brushes.White,
                FontWeight = FontWeights.Bold,
                FontSize = keyH * 0.55,
                FontFamily = new FontFamily("Arial Black"),
                Width = keyW,
                TextAlignment = TextAlignment.Center,
                IsHitTestVisible = false,
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(0x10, 0x18, 0x30),
                    ShadowDepth = 3,
                    Direction = 315,
                    BlurRadius = 2,
                    Opacity = 0.95
                }
            };
            Canvas.SetLeft(letter, cx - keyW / 2);
            Canvas.SetTop(letter, hitLineY - keyH * 0.36);
            Canvas.SetZIndex(letter, 501);
            AddDecor(letter);
        }

        // Перекладина линии попадания убрана — она давала «углы» за краями
        // клавиш и полосу поперёк центра; ориентир — сами клавиши

        // Шкала буста: вертикальная фиолетовая колонка справа от дорожки,
        // по вертикали — на уровне дорожки (центр между горизонтом и линией)
        double gaugeH = Math.Min(470, hitLineY * 0.82);
        double gaugeX = fieldRight + 36;
        double gaugeY = (horizonY + hitLineY) / 2 - gaugeH / 2;
        _boostGaugeHeight = gaugeH - 12;
        _boostGaugeTop = gaugeY + 6;
        var gaugeOuter = new Rectangle
        {
            Width = 26,
            Height = gaugeH,
            RadiusX = 13,
            RadiusY = 13,
            Fill = new SolidColorBrush(Color.FromArgb(70, 18, 8, 40)),
            Stroke = new SolidColorBrush(Color.FromArgb(170, 0xB0, 0x4D, 0xFF)),
            StrokeThickness = 2.5
        };
        Canvas.SetLeft(gaugeOuter, gaugeX);
        Canvas.SetTop(gaugeOuter, gaugeY);
        Canvas.SetZIndex(gaugeOuter, 500);
        AddDecor(gaugeOuter);

        _boostGaugeFill = new Rectangle
        {
            Width = 14,
            Height = 0,
            RadiusX = 7,
            RadiusY = 7,
            Fill = BoostGaugeIdleBrush
        };
        Canvas.SetLeft(_boostGaugeFill, gaugeX + 6);
        Canvas.SetTop(_boostGaugeFill, _boostGaugeTop + _boostGaugeHeight);
        Canvas.SetZIndex(_boostGaugeFill, 501);
        AddDecor(_boostGaugeFill);
    }

    private static FrameworkElement CreateNoteVisual(Note note)
    {
        var head = new Rectangle
        {
            Fill = NoteHeadBrushes[note.Lane],
            Stroke = NoteStrokeBrushes[note.Lane],
            StrokeThickness = 3.5,
            VerticalAlignment = VerticalAlignment.Bottom,
            RenderTransform = new ScaleTransform(1, 1),
            RenderTransformOrigin = new Point(0.5, 0.5)
        };

        if (!note.IsHold)
            return head;

        var trail = new Rectangle
        {
            RadiusX = 8,
            RadiusY = 8,
            Fill = TrailBrushes[note.Lane],
            Stroke = TrailStrokeBrushes[note.Lane],
            StrokeThickness = 2,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch
        };

        var container = new Grid
        {
            RenderTransform = new ScaleTransform(1, 1),
            RenderTransformOrigin = new Point(0.5, 0.5)
        };
        container.Children.Add(trail);
        container.Children.Add(head);
        return container;
    }

    private void FadeOutNote(FrameworkElement visual, GameEngine.RuntimeNote note)
    {
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
        fade.Completed += (_, _) =>
        {
            GameCanvas.Children.Remove(visual);
            _visuals.Remove(note);
            _fading.Remove(note);
        };
        visual.BeginAnimation(OpacityProperty, fade);
        if (visual.RenderTransform is ScaleTransform scale)
        {
            var growX = new DoubleAnimation(1.18, TimeSpan.FromMilliseconds(180));
            var growY = new DoubleAnimation(1.18, TimeSpan.FromMilliseconds(180));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, growX);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, growY);
        }
    }

    private static void StyleNoteVisual(FrameworkElement visual, double w, double h)
    {
        switch (visual)
        {
            case Rectangle rect:
                rect.Width = w;
                rect.Height = h;
                rect.RadiusX = h / 2;
                rect.RadiusY = h / 2;
                break;
            case Grid grid:
                grid.Width = w;
                if (grid.Children[0] is Rectangle trail) trail.Width = w * 0.42;
                if (grid.Children[^1] is Rectangle head)
                {
                    head.Width = w;
                    head.Height = h;
                    head.RadiusX = h / 2;
                    head.RadiusY = h / 2;
                }
                break;
        }
    }

    private static Shape? GetHead(FrameworkElement visual) =>
        visual as Shape ?? (visual as Grid)?.Children[^1] as Shape;

    private void UpdateHud()
    {
        ScoreText.Text = _engine.Score.ToString();
        AccuracyText.Text = $"{_engine.Accuracy:F1}%";

        // Вертикальная фиолетовая шкала буста: заполнение снизу вверх;
        // при готовности пульсирует; во время буста шкала убывает вместе
        // с остатком времени и переливается тёмно-фиолетовым светом
        if (_boostGaugeFill == null)
            return;
        double frac = _engine.BoostActive
            ? (double)_engine.BoostRemainingMs / GameEngine.BoostDurationMs
            : (double)_engine.BoostCharge / GameEngine.BoostChargeMax;
        double h = _boostGaugeHeight * Math.Clamp(frac, 0, 1);
        _boostGaugeFill.Height = h;
        Canvas.SetTop(_boostGaugeFill, _boostGaugeTop + (_boostGaugeHeight - h));
        if (_engine.BoostActive)
        {
            _boostGaugeFill.Fill = BoostGaugeActiveBrush;
            // перелив: две волны свечения с разной частотой и фазой
            double t = DateTime.Now.TimeOfDay.TotalMilliseconds;
            _boostGaugeFill.Opacity = 0.62 + 0.22 * Math.Sin(t * 0.011) + 0.16 * Math.Sin(t * 0.023 + 1.7);
        }
        else if (_engine.BoostReady)
        {
            _boostGaugeFill.Fill = BoostGaugeReadyBrush;
            _boostGaugeFill.Opacity = 0.7 + 0.3 * Math.Sin(DateTime.Now.TimeOfDay.TotalMilliseconds * 0.012);
        }
        else
        {
            _boostGaugeFill.Fill = BoostGaugeIdleBrush;
            _boostGaugeFill.Opacity = 0.9;
        }
    }

    // ------------------------- Искры -------------------------

    private void SpawnSparks(int lane)
    {
        double laneWidth = Math.Min(GameCanvas.ActualWidth * 0.72, _laneCount == 5 ? 900 : 760) / _laneCount;
        double fieldLeft = (GameCanvas.ActualWidth - laneWidth * _laneCount) / 2;
        double cx = fieldLeft + lane * laneWidth + laneWidth / 2;
        double h = GameCanvas.ActualHeight;
        double hitLineY = h - Math.Clamp(h * 0.21, 120, 170);

        for (int i = 0; i < 10; i++)
        {
            var visual = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = SparkBrushes[lane],
                IsHitTestVisible = false
            };
            var spark = new Spark
            {
                Visual = visual,
                Vx = (_random.NextDouble() - 0.5) * 350,
                Vy = -(_random.NextDouble() * 300 + 80),
                Life = 0.7 + _random.NextDouble() * 0.3
            };
            Canvas.SetLeft(visual, cx);
            Canvas.SetTop(visual, hitLineY);
            GameCanvas.Children.Add(visual);
            _sparks.Add(spark);
        }
    }

    private void UpdateSparks(double dt)
    {
        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            var s = _sparks[i];
            s.Life -= dt * 2.2;
            if (s.Life <= 0)
            {
                GameCanvas.Children.Remove(s.Visual);
                _sparks.RemoveAt(i);
                continue;
            }
            double x = Canvas.GetLeft(s.Visual) + s.Vx * dt;
            double y = Canvas.GetTop(s.Visual) + s.Vy * dt;
            s.Vy += 500 * dt;
            Canvas.SetLeft(s.Visual, x);
            Canvas.SetTop(s.Visual, y);
            s.Visual.Opacity = Math.Max(0, s.Life);
        }
    }

    // ------------------------- Оценки и события движка -------------------------

    private void OnNoteJudged(GameEngine.RuntimeNote note, HitResult result)
    {
        ShowJudgment(result);
        if (result != HitResult.Miss)
        {
            SpawnSparks(note.Data.Lane);
            if (_engine.Combo >= 5)
                ShowCombo(_engine.Combo);
        }
    }

    private void ShowBoostActivated()
    {
        JudgmentText.Text = "БУСТ ×2!";
        JudgmentText.Foreground = BoostBlinkBrush;
        JudgmentText.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(900)));
        JudgmentScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(1.5, 1.0, TimeSpan.FromMilliseconds(300)));
        JudgmentScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(1.5, 1.0, TimeSpan.FromMilliseconds(300)));
    }

    private void ShowJudgment(HitResult result)
    {
        JudgmentText.Text = Judge.ToRussian(result);
        JudgmentText.Foreground = result switch
        {
            HitResult.Perfect => new SolidColorBrush(Color.FromRgb(0x00, 0xE5, 0xFF)),
            HitResult.Great => new SolidColorBrush(Color.FromRgb(0x29, 0x79, 0xFF)),
            HitResult.Good => new SolidColorBrush(Color.FromRgb(0x7C, 0x4D, 0xFF)),
            _ => new SolidColorBrush(Color.FromRgb(0xFF, 0x52, 0x52))
        };
        JudgmentText.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(700)));
        // «Отскок» оценки
        JudgmentScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(1.35, 1.0, TimeSpan.FromMilliseconds(250)));
        JudgmentScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(1.35, 1.0, TimeSpan.FromMilliseconds(250)));
    }

    private void ShowCombo(int combo)
    {
        ComboText.Text = $"x{combo}";
        ComboText.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.75, TimeSpan.FromMilliseconds(300)));
        ComboScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(1.25, 1.0, TimeSpan.FromMilliseconds(200)));
        ComboScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(1.25, 1.0, TimeSpan.FromMilliseconds(200)));
    }

    private void OnPlaybackEnded(object? sender, EventArgs e)
    {
        // Событие приходит из потока NAudio
        Dispatcher.Invoke(() =>
        {
            if (!_ended && _engine.IsFinished)
                FinishWithDelay();
        });
    }

    private async void FinishWithDelay()
    {
        if (_ended)
            return;
        _ended = true;
        await Task.Delay(900);
        _player.Stop();
        MainWindow.NavigateTo(new ResultsPage(_song, _engine, _difficulty, _instrument));
    }

    // ------------------------- Ввод -------------------------

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.IsRepeat)
            return;

        if (e.Key == Key.Escape)
        {
            TogglePause();
            e.Handled = true;
            return;
        }

        // Отдельная кнопка буста — Space
        if (e.Key == Key.Space)
        {
            if (!_paused && !_ended && _engine.TryActivateBoost())
                ShowBoostActivated();
            e.Handled = true;
            return;
        }

        if (_paused || _ended)
            return;

        int lane = Array.IndexOf(_laneKeys, e.Key);
        if (lane >= 0)
        {
            _engine.KeyDown(lane, SyncedPositionMs);
            FlashReceptor(lane, true);
            e.Handled = true;
        }
    }

    private void OnKeyUp(object sender, KeyEventArgs e)
    {
        int lane = Array.IndexOf(_laneKeys, e.Key);
        if (lane >= 0)
        {
            if (!_paused && !_ended)
                _engine.KeyUp(lane, SyncedPositionMs);
            FlashReceptor(lane, false);
            e.Handled = true;
        }
    }

    private void FlashReceptor(int lane, bool pressed)
    {
        var key = _receptors[lane];
        if (key == null)
            return;
        key.Fill = pressed ? ReceptorFlashBrushes[lane] : NoteHeadBrushes[lane];
        key.StrokeThickness = pressed ? 6 : 4;
        // мягкое «вжатие» клавиши при нажатии — без резкого выталкивания
        if (key.RenderTransform is ScaleTransform scale)
        {
            double to = pressed ? 0.93 : 1.0;
            var easeIn = new QuadraticEase { EasingMode = EasingMode.EaseIn };
            var easeOut = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(pressed ? 70 : 200))
            { EasingFunction = pressed ? easeIn : easeOut };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            var animY = new DoubleAnimation(to, TimeSpan.FromMilliseconds(pressed ? 70 : 200))
            { EasingFunction = pressed ? easeIn : easeOut };
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, animY);
        }
    }

    // ------------------------- Пауза -------------------------

    private void TogglePause()
    {
        if (_ended)
            return;

        _paused = !_paused;
        if (_paused)
        {
            _player.Pause();
            _engine.ReleaseAllKeys();
            PauseOverlay.Visibility = Visibility.Visible;
        }
        else
        {
            PauseOverlay.Visibility = Visibility.Collapsed;
            _player.Play();
            Focus();
        }
    }

    private void Resume_Click(object sender, RoutedEventArgs e)
    {
        if (_paused)
            TogglePause();
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        _ended = true;
        _player.Stop();
        MainWindow.NavigateTo(new GamePage(_song, _difficulty, _instrument, _speed));
    }

    private void Quit_Click(object sender, RoutedEventArgs e)
    {
        _ended = true;
        _player.Stop();
        MainWindow.NavigateTo(new MenuPage());
    }
}
