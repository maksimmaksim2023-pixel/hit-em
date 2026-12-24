namespace RhythmGame.Audio;

public static class Fft
{
    public static double[] MagnitudeSpectrum(float[] samples)
    {
        int n = samples.Length;
        if ((n & (n - 1)) != 0)
            throw new ArgumentException("Длина блока должна быть степенью двойки.", nameof(samples));

        var re = new double[n];
        var im = new double[n];
        for (int i = 0; i < n; i++)
            re[i] = samples[i];

        Transform(re, im);

        var magnitudes = new double[n / 2];
        for (int i = 0; i < n / 2; i++)
            magnitudes[i] = Math.Sqrt(re[i] * re[i] + im[i] * im[i]);
        return magnitudes;
    }

    public static double[] Autocorrelation(float[] samples)
    {
        int win = samples.Length;
        int n = win * 2; // паддинг до двойной длины — линейная, а не циклическая свёртка
        var re = new double[n];
        var im = new double[n];
        for (int i = 0; i < win; i++)
            re[i] = samples[i];

        Transform(re, im);

        // Мощностный спектр |X|²
        for (int i = 0; i < n; i++)
        {
            re[i] = re[i] * re[i] + im[i] * im[i];
            im[i] = 0;
        }

        // Обратное FFT: конъюгирование знака + нормировка на n
        InverseTransform(re, im);

        var acf = new double[win];
        for (int lag = 0; lag < win; lag++)
            acf[lag] = re[lag] / n;
        return acf;
    }

    private static void InverseTransform(double[] re, double[] im)
    {
        for (int i = 0; i < im.Length; i++)
            im[i] = -im[i];
        Transform(re, im);
        double n = re.Length;
        for (int i = 0; i < n; i++)
        {
            re[i] /= n;
            im[i] = -im[i] / n;
        }
    }

    private static void Transform(double[] re, double[] im)
    {
        int n = re.Length;

        // Бит-реверсивная перестановка
        int bits = (int)Math.Log2(n);
        for (int i = 0; i < n; i++)
        {
            int j = ReverseBits(i, bits);
            if (j > i)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }

        for (int size = 2; size <= n; size *= 2)
        {
            double angle = -2.0 * Math.PI / size;
            double wRe = Math.Cos(angle);
            double wIm = Math.Sin(angle);
            for (int start = 0; start < n; start += size)
            {
                double curRe = 1.0, curIm = 0.0;
                for (int k = 0; k < size / 2; k++)
                {
                    int even = start + k;
                    int odd = start + k + size / 2;
                    double tRe = re[odd] * curRe - im[odd] * curIm;
                    double tIm = re[odd] * curIm + im[odd] * curRe;
                    re[odd] = re[even] - tRe;
                    im[odd] = im[even] - tIm;
                    re[even] += tRe;
                    im[even] += tIm;
                    double nextRe = curRe * wRe - curIm * wIm;
                    curIm = curRe * wIm + curIm * wRe;
                    curRe = nextRe;
                }
            }
        }
    }

    private static int ReverseBits(int value, int bits)
    {
        int result = 0;
        for (int i = 0; i < bits; i++)
        {
            result = (result << 1) | (value & 1);
            value >>= 1;
        }
        return result;
    }
}
