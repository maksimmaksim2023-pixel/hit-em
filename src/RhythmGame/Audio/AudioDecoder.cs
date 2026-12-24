using NAudio.Wave;

namespace RhythmGame.Audio;

public static class AudioDecoder
{
    public const int AnalysisSampleRate = 44100;

    public static float[] DecodeToMono(string path)
    {
        using var reader = new AudioFileReader(path);
        var format = WaveFormat.CreateIeeeFloatWaveFormat(AnalysisSampleRate, 1);

        ISampleProvider provider = reader;
        // Приводим число каналов к моно
        if (reader.WaveFormat.Channels == 2)
            provider = new NAudio.Wave.SampleProviders.StereoToMonoSampleProvider(provider);
        // Приводим частоту дискретизации к рабочей
        if (reader.WaveFormat.SampleRate != AnalysisSampleRate)
            provider = new NAudio.Wave.SampleProviders.WdlResamplingSampleProvider(provider, AnalysisSampleRate);

        var samples = new List<float>((int)(reader.TotalTime.TotalSeconds * AnalysisSampleRate) + AnalysisSampleRate);
        var buffer = new float[AnalysisSampleRate]; // блоки по секунде
        int read;
        while ((read = provider.Read(buffer, 0, buffer.Length)) > 0)
        {
            for (int i = 0; i < read; i++)
                samples.Add(buffer[i]);
        }
        return samples.ToArray();
    }
}
