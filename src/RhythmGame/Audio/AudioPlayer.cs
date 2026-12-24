using NAudio.Dsp;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using RhythmGame.Game;

namespace RhythmGame.Audio;

public sealed class AudioPlayer : IDisposable
{
    public const int LeadInMs = 2000;

    private AudioFileReader? _reader;
    private WaveOutEvent? _output;
    private string? _currentPath;

    public event EventHandler? PlaybackEnded;

    public bool IsLoaded => _reader != null;

    public bool IsPlaying => _output?.PlaybackState == PlaybackState.Playing;

    public bool IsPaused => _output?.PlaybackState == PlaybackState.Paused;

    public long PositionMs
    {
        get
        {
            if (_output == null || _reader == null) return 0;
            return _output.GetPosition() * 1000L / _output.OutputWaveFormat.AverageBytesPerSecond;
        }
    }

    public long DurationMs => _reader == null ? 0 : (long)_reader.TotalTime.TotalMilliseconds + LeadInMs;

    public float[]? WaveData { get; private set; }

    public float Volume
    {
        get => _reader?.Volume ?? 1f;
        set { if (_reader != null) _reader.Volume = Math.Clamp(value, 0f, 1f); }
    }

    public void Load(string path, PlayInstrument instrument = PlayInstrument.Vocal)
    {
        Unload();
        _reader = new AudioFileReader(path);
        // Тишина в начале: игрок успевает приготовиться, ноты сдвигаются вместе со звуком
        ISampleProvider chain = new OffsetSampleProvider(_reader)
        {
            DelayBy = TimeSpan.FromMilliseconds(LeadInMs)
        };
        // Выбранный инструмент звучит громче остальных, как в Fortnite Festival:
        // его полоса поднимается, остальные приглушаются — партию слышно чётко
        chain = new InstrumentEqProvider(chain, instrument);
        // Малая задержка вывода — меньше рассинхрон между звуком и позицией файла
        _output = new WaveOutEvent { DesiredLatency = 60, NumberOfBuffers = 3 };
        _output.Init(chain.ToWaveProvider16());
        _output.PlaybackStopped += OnPlaybackStopped;
        _currentPath = path;

        // Декодируем сигнал для фоновой волны; ошибка здесь не должна мешать игре
        try
        {
            WaveData = AudioDecoder.DecodeToMono(path);
        }
        catch
        {
            WaveData = null;
        }
    }

    private sealed class InstrumentEqProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly BiQuadFilter[][] _channelFilters;

        public InstrumentEqProvider(ISampleProvider source, PlayInstrument instrument)
        {
            _source = source;
            int channels = source.WaveFormat.Channels;
            _channelFilters = new BiQuadFilter[channels][];
            for (int c = 0; c < channels; c++)
                _channelFilters[c] = BuildFilters(source.WaveFormat.SampleRate, instrument);
        }

        public WaveFormat WaveFormat => _source.WaveFormat;

        private static BiQuadFilter[] BuildFilters(int sr, PlayInstrument instrument) => instrument switch
        {
            PlayInstrument.Vocal => new[]
            {
                BiQuadFilter.LowShelf(sr, 130f, 0.7f, -7f),
                BiQuadFilter.PeakingEQ(sr, 300f, 1.0f, -7f),
                BiQuadFilter.PeakingEQ(sr, 1300f, 0.9f, 12f),    // голос громче
                BiQuadFilter.HighShelf(sr, 3400f, 0.7f, -7f)
            },
            PlayInstrument.Lead => new[]
            {
                BiQuadFilter.LowShelf(sr, 140f, 0.7f, -8f),
                BiQuadFilter.PeakingEQ(sr, 300f, 1.0f, -7f),
                BiQuadFilter.PeakingEQ(sr, 1300f, 1.0f, -7f),
                BiQuadFilter.HighShelf(sr, 3000f, 0.7f, 12f)     // бит и верхи громче
            },
            _ => Array.Empty<BiQuadFilter>()
        };

        public int Read(float[] buffer, int offset, int count)
        {
            int read = _source.Read(buffer, offset, count);
            int channels = _channelFilters.Length;
            for (int i = 0; i < read; i++)
            {
                var filters = _channelFilters[i % channels];
                // Запас по громкости, чтобы усиление не клиппило, и жёсткий клип-ограничитель
                float v = buffer[offset + i] * 0.55f;
                foreach (var f in filters)
                    v = f.Transform(v);
                buffer[offset + i] = Math.Clamp(v, -1f, 1f);
            }
            return read;
        }
    }

    public void Play() => _output?.Play();

    public void Pause() => _output?.Pause();

    public void Stop()
    {
        _output?.Stop();
        if (_reader != null)
            _reader.Position = 0;
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        // Событие приходит из потока NAudio — перебрасываем в UI-поток через Dispatcher вызывающей стороны
        if (_output != null && _reader != null &&
            _reader.Position >= _reader.Length && !IsPaused)
        {
            PlaybackEnded?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Unload()
    {
        if (_output != null)
        {
            _output.PlaybackStopped -= OnPlaybackStopped;
            _output.Dispose();
            _output = null;
        }
        if (_reader != null)
        {
            _reader.Dispose();
            _reader = null;
        }
        WaveData = null;
        _currentPath = null;
    }

    public void Dispose() => Unload();
}
