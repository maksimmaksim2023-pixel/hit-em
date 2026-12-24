namespace RhythmGame.Audio;

using System.IO;

public static class OnsetDetector
{
    private const int WindowSize = 1024;        

    private const int HopSize = 256;

    private static readonly double[] BandEdgesHz = { 20, 150, 500, 2500, 14000 };

    public const int BandCount = 4;

    private const double SustainEnergyRatio = 0.45;

    public const int MinSustainMs = 250;

    public readonly record struct Onset(int TimeMs, int Band, int SustainMs, int SubLane,
        double SusFlux = 0);

    private sealed class Spectrum
    {
        public int FrameCount;
        public double FrameMs;
        public double BinHz;
        public float[] Window = Array.Empty<float>();
        public int[] BandFrom = Array.Empty<int>();
        public int[] BandTo = Array.Empty<int>();
        public double[][] BandFlux = Array.Empty<double[]>();
        public double[][] BandEnergy = Array.Empty<double[]>();
        public double[] VocalFlatness = Array.Empty<double>();
        public int[] VocalPeakCount = Array.Empty<int>();
        public int[] VocalPeakBin = Array.Empty<int>();
        public double[] TotalEnergy = Array.Empty<double>();
        public double[] TotalFlux = Array.Empty<double>();
        public double[] BandMeanFlux = Array.Empty<double>();
    }

    private static Spectrum Analyze(float[] samples, int sampleRate, IProgress<double>? progress = null)
    {
        int frameCount = (samples.Length - WindowSize) / HopSize + 1;
        var sp = new Spectrum { FrameCount = frameCount, FrameMs = 1000.0 * HopSize / sampleRate };

        // Окно Хэмминга — уменьшает растекание спектра
        sp.Window = new float[WindowSize];
        for (int i = 0; i < WindowSize; i++)
            sp.Window[i] = (float)(0.54 - 0.46 * Math.Cos(2.0 * Math.PI * i / (WindowSize - 1)));

        sp.BinHz = (double)sampleRate / WindowSize;
        int magLength = WindowSize / 2 + 1;

        // Границы полос в отсчётах спектра
        sp.BandFrom = new int[BandCount];
        sp.BandTo = new int[BandCount];
        for (int band = 0; band < BandCount; band++)
        {
            sp.BandFrom[band] = Math.Min((int)(BandEdgesHz[band] / sp.BinHz), magLength - 1);
            sp.BandTo[band] = Math.Max(sp.BandFrom[band] + 1, Math.Min((int)(BandEdgesHz[band + 1] / sp.BinHz), magLength));
        }

        // 1. Спектральный поток и энергия — отдельно по каждой полосе;
        //    заодно плоскостность спектра вокальной полосы: голос тональный
        //    (низкая плоскостность), бит и шумы — высокая
        sp.BandFlux = new double[BandCount][];
        sp.BandEnergy = new double[BandCount][];
        for (int band = 0; band < BandCount; band++)
        {
            sp.BandFlux[band] = new double[frameCount];
            sp.BandEnergy[band] = new double[frameCount];
        }
        sp.VocalFlatness = new double[frameCount];
        sp.VocalPeakCount = new int[frameCount];
        sp.VocalPeakBin = new int[frameCount];
        sp.TotalEnergy = new double[frameCount];
        sp.TotalFlux = new double[frameCount];

        double[]? prevMag = null;
        var block = new float[WindowSize];

        for (int frame = 0; frame < frameCount; frame++)
        {
            int offset = frame * HopSize;
            for (int i = 0; i < WindowSize; i++)
                block[i] = samples[offset + i] * sp.Window[i];

            double[] mag = Fft.MagnitudeSpectrum(block);

            for (int band = 0; band < BandCount; band++)
            {
                double energy = 0;
                for (int i = sp.BandFrom[band]; i < sp.BandTo[band]; i++)
                    energy += mag[i] * mag[i];
                sp.BandEnergy[band][frame] = energy;

                if (prevMag != null)
                {
                    double f = 0;
                    for (int i = sp.BandFrom[band]; i < sp.BandTo[band]; i++)
                    {
                        double diff = mag[i] - prevMag[i];
                        if (diff > 0) f += diff;
                    }
                    sp.BandFlux[band][frame] = f;
                }
            }

            // Плоскостность = геометрическое/арифметическое среднее амплитуд
            // бинов вокальной полосы: у гармоничного голоса спектр сосредоточен
            // в нескольких пиках (0,05–0,3), у рабэба/хэтов/шума он равномерен (0,5–1)
            double geo = 0, arith = 0;
            int bins = 0;
            for (int i = sp.BandFrom[2]; i < sp.BandTo[2]; i++)
            {
                geo += Math.Log(mag[i] + 1e-12);
                arith += mag[i];
                bins++;
            }
            sp.VocalFlatness[frame] = Math.Exp(geo / bins) / (arith / bins + 1e-12);

            // Структура пиков вокальной полосы: голос держится на 1–3 формантах
            // (мало сильных пиков), синт-лид — расчёска равных гармоник (много)
            double maxMag = 0;
            int maxBin = sp.BandFrom[2];
            for (int i = sp.BandFrom[2]; i < sp.BandTo[2]; i++)
                if (mag[i] > maxMag) { maxMag = mag[i]; maxBin = i; }
            int peaks = 0;
            if (maxMag > 0)
                for (int i = sp.BandFrom[2]; i < sp.BandTo[2]; i++)
                    if (mag[i] > maxMag * 0.3) peaks++;
            sp.VocalPeakCount[frame] = peaks;
            sp.VocalPeakBin[frame] = maxBin;

            prevMag = mag;
            if (frame % 200 == 0)
                progress?.Report((double)frame / frameCount * 0.6); // 60% — анализ, 40% — отбор пиков
        }

        sp.BandMeanFlux = new double[BandCount];
        for (int band = 0; band < BandCount; band++)
        {
            double sum = 0;
            for (int frame = 0; frame < frameCount; frame++)
            {
                sum += sp.BandFlux[band][frame];
                sp.TotalFlux[frame] += sp.BandFlux[band][frame];
                sp.TotalEnergy[frame] += sp.BandEnergy[band][frame];
            }
            sp.BandMeanFlux[band] = sum / Math.Max(1, frameCount);
        }

        return sp;
    }

    public static void VocalDiagnostics(float[] samples, int sampleRate, TextWriter output)
    {
        var sp = Analyze(samples, sampleRate);
        int framesPerSec = (int)Math.Round(1000.0 / sp.FrameMs);
        output.WriteLine($"кадров {sp.FrameCount}, {sp.FrameMs:F1} мс/кадр");
        output.WriteLine("сек | доля энергии (медиана) | плоскостность (медиана) | вокал.поток>ср*1.5 | лид.поток>ср*1.5");
        for (int sec = 0; sec * framesPerSec < sp.FrameCount; sec++)
        {
            int from = sec * framesPerSec;
            int to = Math.Min(sp.FrameCount, from + framesPerSec);
            var shares = new List<double>();
            var flats = new List<double>();
            int vocalFluxHot = 0, leadFluxHot = 0;
            for (int f = from; f < to; f++)
            {
                double share = sp.BandEnergy[2][f] / Math.Max(sp.TotalEnergy[f], 1e-12);
                shares.Add(share);
                flats.Add(sp.VocalFlatness[f]);
                if (sp.BandFlux[2][f] > sp.BandMeanFlux[2] * 1.5) vocalFluxHot++;
                if (sp.BandFlux[3][f] > sp.BandMeanFlux[3] * 1.5) leadFluxHot++;
            }
            shares.Sort();
            flats.Sort();
            output.WriteLine($"{sec,3} | {shares[shares.Count / 2]:F3}                  | {flats[flats.Count / 2]:F3}                   | {vocalFluxHot,3}              | {leadFluxHot,3}");
        }
    }

    private static (double[] Env, double[] Mean) ComputeBandEnv(Spectrum sp, int band)
    {
        int frameCount = sp.FrameCount;
        const int smoothRadius = 4;   // ≈25 мс сглаживание
        const int meanRadius = 300;   // ≈2 с скользящее среднее
        var raw = sp.BandEnergy[band];
        var sm = new double[frameCount];
        for (int f = 0; f < frameCount; f++)
        {
            double sum = 0;
            int cnt = 0;
            for (int j = Math.Max(0, f - smoothRadius);
                 j <= Math.Min(frameCount - 1, f + smoothRadius); j++)
            {
                sum += raw[j];
                cnt++;
            }
            sm[f] = sum / cnt;
        }

        var mean = new double[frameCount];
        double windowSum = 0;
        for (int f = 0; f < frameCount; f++)
        {
            windowSum += sm[f];
            if (f >= 2 * meanRadius + 1)
                windowSum -= sm[f - 2 * meanRadius - 1];
            mean[f] = windowSum / Math.Min(f + 1, 2 * meanRadius + 1);
        }
        return (sm, mean);
    }

    private static double NormFlux(Spectrum sp, int band, int frame) =>
        sp.BandFlux[band][frame] / Math.Max(sp.BandMeanFlux[band], 1e-12);

    public static void VocalFrameDump(float[] samples, int sampleRate, int fromMs, int toMs, TextWriter output)
    {
        var sp = Analyze(samples, sampleRate);
        var (env, envMean) = ComputeBandEnv(sp, 2);
        const double thresholdK = 1.15; // Extreme
        const int minGapMs = 90;
        int localRadius = Math.Max(1, (int)(250 / sp.FrameMs));
        int frameCount = sp.FrameCount;
        var flux = sp.BandFlux[2];
        var percussive = new bool[sp.FrameCount];
        for (int f = 0; f < sp.FrameCount; f++)
        {
            int hot = 0;
            for (int b = 0; b < BandCount; b++)
                if (NormFlux(sp, b, f) > 1.5) hot++;
            percussive[f] = hot >= 3;
        }
        int lastNote = -1_000_000;

        output.WriteLine("время | доля  | лид.доля | плоск | пиков | дрбин | окр/ср | вок.пот | лид.пот | решение");
        for (int f = 1; f < frameCount - 1; f += 3) // ≈17 мс на строку
        {
            int t = (int)(f * sp.FrameMs);
            if (t < fromMs) continue;
            if (t > toMs) break;

            double share = sp.BandEnergy[2][f] / Math.Max(sp.TotalEnergy[f], 1e-12);
            double leadShare = sp.BandEnergy[3][f] / Math.Max(sp.TotalEnergy[f], 1e-12);
            double envRatio = env[f] / Math.Max(envMean[f], 1e-12);
            double vNorm = NormFlux(sp, 2, f);
            double lNorm = NormFlux(sp, 3, f);
            // Дрейф доминирующей гармоники за полсекунды вперёд: синт-лид —
            // 0–1 бин (лазерно ровно), голос — шире (шум, вибрато, форманты)
            int lo = int.MaxValue, hi = int.MinValue;
            for (int j = f; j < Math.Min(frameCount, f + 86); j++)
            {
                if (sp.VocalPeakBin[j] < lo) lo = sp.VocalPeakBin[j];
                if (sp.VocalPeakBin[j] > hi) hi = sp.VocalPeakBin[j];
            }
            int drift = hi - lo;

            bool fluxPeak = flux[f] > flux[f - 1] && flux[f] >= flux[f + 1];
            bool envPeak = env[f] >= env[f - 1] && env[f] >= env[f + 1] && envRatio > 0.78;
            bool envRise = f > 4 && envRatio > 1.0 && env[f] > env[f - 4] * 1.18;
            bool envTrigger = envPeak || envRise;
            string verdict;
            if (!fluxPeak && !envTrigger) verdict = "—";
            else
            {
                bool shareOk = share >= 0.10 || (share >= 0.06 && envRatio > 0.95);
                bool voiceLike = sp.VocalPeakCount[f] >= 7 ||
                                 (sp.VocalPeakCount[f] >= 3 &&
                                  !IsSynthLikeStablePitch(samples, sampleRate, f));
                bool beatHit = (lNorm > 2.3 && sp.VocalFlatness[f] > 0.55) ||
                               (percussive[f] && sp.VocalFlatness[f] > 0.45);
                double mean = 0;
                int from = Math.Max(0, f - localRadius), to = Math.Min(frameCount, f + localRadius + 1);
                for (int i = from; i < to; i++) mean += flux[i];
                mean /= to - from;
                bool fluxOk = flux[f] >= mean * thresholdK && flux[f] > 0;
                if (fluxOk && sp.VocalFlatness[f] > 0.7) fluxOk = false;
                if (!shareOk) verdict = "xдоля";
                else if (!voiceLike) verdict = "xпики";
                else if (beatHit) verdict = "xбит";
                else if (!fluxOk && !envTrigger) verdict = "xпоток";
                else if (t - lastNote < minGapMs) verdict = "xзазор";
                else { verdict = "НОТА"; lastNote = t; }

                // susflux: средний нормированный поток вокальной полосы в ~350 мс
                // после атаки. Голос шевелится (вибрато, форманты, дыхание) —
                // поток держится выше нуля; синт-плак после атаки затухает в 0.
                if (verdict == "НОТА" || verdict == "xбит" || verdict == "xпоток")
                {
                    double sum = 0; int cnt = 0;
                    for (int j = f; j < Math.Min(frameCount, f + 60); j++)
                    { sum += NormFlux(sp, 2, j); cnt++; }
                    verdict += $" sus={sum / cnt:F2}";
                }
            }
            output.WriteLine($"{t,6} | {share:F3} | {leadShare:F3} | {sp.VocalFlatness[f]:F3} | {sp.VocalPeakCount[f],4} | {drift,4} | {envRatio,5:F2} | {vNorm,6:F2} | {lNorm,6:F2} | {verdict}");
        }
    }

    public static List<Onset> Detect(float[] samples, int sampleRate, double thresholdK, int minGapMs,
        IProgress<double>? progress = null)
    {
        int frameCount = (samples.Length - WindowSize) / HopSize + 1;
        if (frameCount < 2)
            return new List<Onset>();

        var sp = Analyze(samples, sampleRate, progress);
        var window = sp.Window;
        var bandFrom = sp.BandFrom;
        var bandTo = sp.BandTo;
        var bandFlux = sp.BandFlux;
        var bandEnergy = sp.BandEnergy;
        var vocalFlatness = sp.VocalFlatness;
        double binHz = sp.BinHz;

        // 2. Сводные характеристики по кадрам: суммарный поток, доли энергии
        //    полос и флаг «перкуссивный кадр» (широкополосная вспышка = удар)
        double frameMs = sp.FrameMs;
        int localRadius = Math.Max(1, (int)(250 / frameMs));

        double NormFlux(int band, int frame) =>
            bandFlux[band][frame] / Math.Max(sp.BandMeanFlux[band], 1e-12);

        var totalFlux = sp.TotalFlux;
        var totalEnergy = sp.TotalEnergy;

        // Перкуссивный кадр: вспышка сразу в трёх и более полосах — характерно
        // для бочки/рабэба/краша; хэты и соло-гитара вспыхивают в 1–2 полосах
        // и остаются мелодическими атаками (хэты — это и есть «бит» лида)
        var percussive = new bool[frameCount];
        for (int frame = 0; frame < frameCount; frame++)
        {
            int hot = 0;
            for (int band = 0; band < BandCount; band++)
                if (NormFlux(band, frame) > 1.5)
                    hot++;
            percussive[frame] = hot >= 3;
        }

        var onsets = new List<Onset>();

        // 3. Ударные: пики суммарного потока на перкуссивных кадрах
        {
            double mean = 0;
            for (int frame = 0; frame < frameCount; frame++)
                mean += totalFlux[frame];
            mean /= frameCount;

            int lastTime = -1_000_000;
            for (int frame = 1; frame < frameCount - 1; frame++)
            {
                if (!percussive[frame])
                    continue;
                if (totalFlux[frame] <= totalFlux[frame - 1] ||
                    totalFlux[frame] < totalFlux[frame + 1])
                    continue; // не локальный максимум
                if (totalFlux[frame] < mean * 1.6)
                    continue;

                int timeMs = (int)Math.Round(frame * frameMs);
                if (timeMs - lastTime < 170)
                    continue;
                lastTime = timeMs;

                int sustainMs = MeasureSustain(bandEnergy[0], frame, frameCount, frameMs);
                int subLane = MeasureSubLane(0, bandFrom, bandTo, frame, sampleRate, samples, window, binHz);
                onsets.Add(new Onset(timeMs, 0, sustainMs, subLane));
            }
        }

        // 4. Мелодические полосы: бас (1), вокал (2), лид (3) — независимо,
        //    без перкуссивных кадров и с проверкой, что полоса реально слышна
        //    (иначе в вокал попадали бы бочка и синтовые проходы)
        //    Порог доли энергии: когда голос звучит, средняя полоса занимает
        //    заметную часть спектра; когда поётся нет — её доля мала. Для вокала
        //    порог ниже: в трепе тяжёлый 808-бас забирает половину энергии,
        //    и голос при этом всё равно звучит
        var minShare = new[] { 0.0, 0.15, 0.10, 0.05 };

        // Сглаженная огибающая энергии полос и её скользящее среднее:
        // поток спектра ловит «новизну», но в плотном миксе (реп поверх бита)
        // слог маскируется — огибающая энергии видит каждый слог напрямую
        var env = new double[BandCount][];
        var envMean = new double[BandCount][];
        for (int band = 1; band < BandCount; band++)
            (env[band], envMean[band]) = ComputeBandEnv(sp, band);

        for (int band = 1; band < BandCount; band++)
        {
            var flux = bandFlux[band];
            int lastTime = -1_000_000;
            int lastNoteFrame = -1_000_000; // кадр последней принятой ноты (для цепочки речи)

            for (int frame = 1; frame < frameCount - 1; frame++)
            {
                bool fluxPeak = flux[frame] > flux[frame - 1] && flux[frame] >= flux[frame + 1];
                // Слог/нота по огибающей: локальный максимум энергии полосы
                // выше скользящего среднего — срабатывает даже когда слог
                // не даёт «новизны» спектра в плотном миксе
                double envRatio = env[band][frame] / Math.Max(envMean[band][frame], 1e-12);
                bool envPeak = env[band][frame] >= env[band][frame - 1] &&
                               env[band][frame] >= env[band][frame + 1] &&
                               envRatio > 0.78;
                // Вход в слог по нарастанию огибающей: плавные вокальные фразы
                // (автотюн, тянутые гласные) не дают строгого локального
                // максимума — огибающая растёт секундами. Такой вход считается
                // атакой, когда энергия полосы выше своего среднего и заметно
                // выросла за последние ~23 мс
                bool envRise = band == 2 && frame > 4 && envRatio > 1.0 &&
                               env[band][frame] > env[band][frame - 4] * 1.18;
                bool envTrigger = envPeak || envRise;
                // Цепочка речи: посреди быстрого флоу ни пика потока, ни всплеска
                // огибающей нет — кадр-кандидат пропускаем дальше только когда
                // огибающая высоко и недавно была нота (дешёвый пре-фильтр;
                // полная проверка — ниже, после гейтов полосы)
                bool speechCandidate = band == 2 && !fluxPeak && !envTrigger &&
                                         envRatio > 1.35 &&
                                         frame - lastNoteFrame <= 350.0 / frameMs;
                if (!fluxPeak && !envTrigger && !speechCandidate)
                    continue;

                // Полоса должна быть слышна в этом кадре. Для вокала порог
                // мягче: в трепе тяжёлый 808 забирает до половины спектра,
                // и голос при этом занимает всего 5–8 % — но огибающая полосы
                // тогда держится выше своего среднего (это и есть голос)
                double share = bandEnergy[band][frame] /
                               Math.Max(totalEnergy[frame], 1e-12);
                if (band == 2)
                {
                    // envRatio > 0.95 (не 1.0): в середине длинной фразы скользящее
                    // среднее догоняет огибающую и отношение проседает к ~1 —
                    // жёсткая единица закрывала гейт посреди флоу
                    bool shareOk = share >= 0.10 || (share >= 0.06 && envRatio > 0.95);
                    if (!shareOk)
                        continue;
                    // Голос против синт-лида. Синтезатор держит расчёску из
                    // меньше 7 сильных гармоник (голос — 8–12 пиков формант);
                    // только для таких кадров включаем проверку стабильности
                    // тона (FFT-АКФ) — для всех кадров анализ в разы медленнее
                    if (sp.VocalPeakCount[frame] < 3)
                        continue; // 1–2 пика — не голос в любом случае
                    if (sp.VocalPeakCount[frame] < 7 && IsSynthLikeStablePitch(samples, sampleRate, frame))
                        continue;
                    // Одновременный всплеск в лиде с «плоским» спектром — хэт/
                    // снейр/синт-лид, а не слог. Пороги выше среднего, иначе
                    // подрезаются живые слоги: в трепе хэты крутятся ВЕЗДЕ,
                    // в том числе под голосом
                    if (NormFlux(3, frame) > 2.3 && vocalFlatness[frame] > 0.55)
                        continue;
                    // Удар в момент входа бита: транзиент одновременно во всех
                    // полосах — это бочка/снейр, а не голос (их обертоны дают
                    // вспышку и в вокальной полосе)
                    if (percussive[frame] && vocalFlatness[frame] > 0.45)
                        continue;
                }
                else if (band == 3 &&
                         NormFlux(2, frame) > 1.5 && vocalFlatness[frame] < 0.55)
                    continue; // голос: его гармоники и сибилянты живут выше 2,5 кГц —
                              // в лиде это обертоны, а не лид; при тональном активном
                              // вокале всплеск верхней полосы — не нота лида
                else if (share < minShare[band])
                    continue;

                int from = Math.Max(0, frame - localRadius);
                int to = Math.Min(frameCount, frame + localRadius + 1);
                double mean = 0;
                for (int i = from; i < to; i++) mean += flux[i];
                mean /= to - from;

                // На перкуссивном кадре (удар одновременно во всех полосах)
                // порог выше: слабый «прострел» транзиента в полосу не считается
                // нотой, а реальная басовая нота вместе с бочкой — считается.
                // Пик огибающей проходит всегда — он и есть слог в плотном миксе.
                // Плоскостность режет только «новизну»: шумовой транзиент
                // (рабэб, клэп) даёт именно всплеск потока. Слог по огибающей
                // проходит всегда — он и есть голос в плотном миксе
                double k = percussive[frame] ? thresholdK * 1.5 : thresholdK;
                bool fluxOk = flux[frame] >= mean * k && flux[frame] > 0;
                if (fluxOk && band == 2 && vocalFlatness[frame] > 0.7)
                    fluxOk = false;
                // Быстрая непрерывная речь: между слогами нет ни пика потока,
                // ни всплеска огибающей — ровный высокий уровень, и дорожка
                // проваливается в пустоту посреди флоу. Продолжаем цепочку,
                // пока огибающая держится заметно выше своего среднего, спектр
                // реально шевелится (поток не ниже локального среднего) и с
                // прошлой ноты прошло не больше ~350 мс — тогда это речь,
                // а не затихающий хвост (у хвоста поток падает в ноль)
                bool speechChain = band == 2 && !fluxOk && !envTrigger &&
                                   envRatio > 1.35 &&
                                   frame - lastNoteFrame <= 350.0 / frameMs &&
                                   flux[frame] >= mean * 1.0 && flux[frame] > 0;
                if (!fluxOk && !envTrigger && !speechChain)
                    continue;

                int timeMs = (int)Math.Round(frame * frameMs);
                if (timeMs - lastTime < minGapMs)
                    continue;
                lastTime = timeMs;
                lastNoteFrame = frame;

                int sustainMs = MeasureSustain(bandEnergy[band], frame, frameCount, frameMs);
                int subLane = MeasureSubLane(band, bandFrom, bandTo, frame, sampleRate, samples, window, binHz);

                double susFlux = 0;
                if (band == 2)
                {
                    // «Живость» после атаки: средний нормированный поток вокальной
                    // полосы в следующие ~350 мс (60 кадров по 5,8 мс)
                    double sum = 0; int cnt = 0;
                    for (int j = frame; j < Math.Min(frameCount, frame + 60); j++)
                    { sum += bandFlux[2][j] / Math.Max(sp.BandMeanFlux[2], 1e-12); cnt++; }
                    susFlux = cnt > 0 ? sum / cnt : 0;
                }

                onsets.Add(new Onset(timeMs, band, sustainMs, subLane, susFlux));
            }

            progress?.Report(0.6 + 0.4 * band / (BandCount - 1));
        }

        progress?.Report(1.0);
        return onsets.OrderBy(o => o.TimeMs).ToList();
    }

    private static bool IsSynthLikeStablePitch(float[] samples, int sampleRate, int onsetFrame)
    {
        const int win = 1024, step = 512, frames = 12; // охват ≈0,5 с после атаки
        double[] f0s = new double[frames];
        int got = 0;
        int baseOff = onsetFrame * HopSize;
        for (int k = 0; k < frames; k++)
        {
            int off = baseOff + k * step;
            if (off + win > samples.Length) break;
            double f0 = AcfPitch(samples, off, win, sampleRate);
            if (f0 > 0) f0s[got++] = f0;
        }
        if (got < 8) return false; // мало данных — не режем
        var sorted = (double[])f0s.Clone();
        Array.Sort(sorted);
        double median = sorted[got / 2];
        if (median <= 0) return false;
        int stable = 0;
        for (int k = 0; k < got; k++)
            if (Math.Abs(f0s[k] - median) / median < 0.02) stable++;
        return (double)stable / got >= 0.7;
    }

    private static double StartPeriodicity(float[] samples, int sampleRate, int onsetFrame)
    {
        const int win = 1024;
        int off = onsetFrame * HopSize + 256;
        if (off + win > samples.Length) return 0;
        var block = new float[win];
        double mean = 0;
        for (int i = 0; i < win; i++) { block[i] = samples[off + i]; mean += block[i]; }
        mean /= win;
        for (int i = 0; i < win; i++) block[i] = (float)(block[i] - mean);
        double[] acf = Fft.Autocorrelation(block);
        if (acf[0] < 1e-9) return 0;
        double best = 0;
        int lo = sampleRate / 1200, hi = Math.Min(sampleRate / 60, win - 1);
        for (int lag = Math.Max(2, lo); lag < hi; lag++)
        {
            double norm = acf[lag] / acf[0];
            if (norm > best) best = norm;
        }
        return best;
    }

    private static double AcfPitch(float[] samples, int offset, int win, int sampleRate)
    {
        var block = new float[win];
        double mean = 0;
        for (int i = 0; i < win; i++)
        {
            block[i] = samples[offset + i];
            mean += block[i];
        }
        mean /= win;
        for (int i = 0; i < win; i++)
            block[i] = (float)(block[i] - mean);

        double[] acf = Fft.Autocorrelation(block);
        double energy0 = acf[0];
        if (energy0 < 1e-9) return 0;

        // Энергия сегмента [lag, win) через префиксные суммы квадратов
        var prefix = new double[win + 1];
        for (int i = 0; i < win; i++)
        {
            double d = block[i];
            prefix[i + 1] = prefix[i] + d * d;
        }

        int lo = sampleRate / 800, hi = Math.Min(sampleRate / 80, win - 1);
        double best = 0;
        int bestLag = 0;
        for (int lag = lo; lag < hi; lag++)
        {
            double e1 = prefix[win] - prefix[lag];
            if (e1 < 1e-9) continue;
            double norm = acf[lag] / Math.Sqrt(energy0 * e1);
            if (norm > best) { best = norm; bestLag = lag; }
        }
        if (bestLag <= 0 || best < 0.5) return 0; // тон не найден — не голос и не синт
        return (double)sampleRate / bestLag;
    }

    private static int MeasureSustain(double[] energy, int onsetFrame, int frameCount, double frameMs)
    {
        double threshold = energy[onsetFrame] * SustainEnergyRatio;
        if (threshold <= 0)
            return 0;

        int frames = 0;
        for (int f = onsetFrame + 1; f < frameCount; f++)
        {
            if (energy[f] < threshold)
                break;
            frames++;
            if (frames * frameMs > 1600) // ограничение длины удержания
                break;
        }

        int sustainMs = (int)(frames * frameMs);
        return sustainMs >= MinSustainMs ? sustainMs : 0;
    }

    private static int MeasureSubLane(int band, int[] bandFrom, int[] bandTo,
        int onsetFrame, int sampleRate, float[] samples, float[] window, double binHz)
    {
        // Накапливаем энергию под-полос по нескольким окнам после атаки
        var subEnergy = new double[5];
        const int framesToAvg = 16; // ≈90 мс — слог уже «раскрылся», высота стабильна
        for (int f = onsetFrame; f < onsetFrame + framesToAvg; f++)
        {
            int offset = f * HopSize;
            if (offset + WindowSize > samples.Length)
                break;

            var block = new float[WindowSize];
            for (int i = 0; i < WindowSize; i++)
                block[i] = samples[offset + i] * window[i];
            double[] mag = Fft.MagnitudeSpectrum(block);

            AddSubEnergies(mag, band, bandFrom[band], bandTo[band], binHz, subEnergy);
        }

        int bestSub = 0;
        double bestEnergy = -1;
        for (int sub = 0; sub < 5; sub++)
        {
            if (subEnergy[sub] > bestEnergy)
            {
                bestEnergy = subEnergy[sub];
                bestSub = sub;
            }
        }
        return bestSub;
    }

    private static void AddSubEnergies(double[] mag, int band, int fromBin, int toBin,
        double binHz, double[] subEnergy)
    {
        double low = BandEdgesHz[band];
        double high = BandEdgesHz[band + 1];
        for (int sub = 0; sub < 5; sub++)
        {
            double subLow = low * Math.Pow(high / low, sub / 5.0);
            double subHigh = low * Math.Pow(high / low, (sub + 1) / 5.0);
            int start = Math.Clamp((int)(subLow / binHz), fromBin, toBin - 1);
            int end = Math.Clamp((int)(subHigh / binHz), start + 1, toBin);

            double energy = 0;
            for (int i = start; i < end; i++)
                energy += mag[i] * mag[i];
            subEnergy[sub] += energy;
        }
    }
}