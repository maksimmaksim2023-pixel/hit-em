using NAudio.Wave;
using RhythmGame.Storage;
using Path = System.IO.Path;
using File = System.IO.File;

namespace RhythmGame.Services;

public static class MenuMusic
{
    private static AudioFileReader? _reader;
    private static WaveOutEvent? _output;
    private static bool _loop = true;

    public static bool IsPlaying => _output?.PlaybackState == PlaybackState.Playing;

    public static void Play()
    {
        try
        {
            if (_reader == null)
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "menu_music.mp3");
                if (!File.Exists(path))
                    return;
                _reader = new AudioFileReader(path);
                _output = new WaveOutEvent { DesiredLatency = 120, NumberOfBuffers = 3 };
                _output.Init(_reader);
                _output.PlaybackStopped += OnStopped;
            }

            if (IsPlaying)
                return;

            _loop = true;
            _reader.Position = 0;
            _reader.Volume = VolumeFromSettings();
            _output!.Play();
        }
        catch
        {
            // Фоновая музыка не критична — игра работает и без неё
        }
    }

    public static void Stop()
    {
        _loop = false;
        try
        {
            _output?.Stop();
            if (_reader != null)
                _reader.Position = 0;
        }
        catch
        {
            // игнорируем
        }
    }

    public static void ApplyVolume()
    {
        if (_reader != null)
            _reader.Volume = VolumeFromSettings();
    }

    private static float VolumeFromSettings() =>
        Math.Clamp(SettingsStore.Current.VolumePercent / 100f * 0.7f, 0f, 1f);

    private static void OnStopped(object? sender, StoppedEventArgs e)
    {
        if (!_loop || _reader == null || _output == null)
            return;
        try
        {
            _reader.Position = 0;
            _output.Play();
        }
        catch
        {
            // поток NAudio — молча пропускаем
        }
    }
}
