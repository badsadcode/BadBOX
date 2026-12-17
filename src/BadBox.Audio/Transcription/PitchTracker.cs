namespace BadBox.Audio.Transcription;

/// <summary>One analysis frame: when, how loud, and the pitch if there is one.</summary>
/// <param name="Time">Centre of the frame, in seconds.</param>
/// <param name="Frequency">Fundamental frequency in Hz, or 0 when there's no clear pitch (silence, breath, consonants).</param>
/// <param name="Clarity">How periodic the sound is, 0..1 (1 = a perfectly clean tone).</param>
/// <param name="Loudness">RMS level of the frame.</param>
public readonly record struct PitchFrame(double Time, double Frequency, double Clarity, double Loudness)
{
    public bool IsVoiced => Frequency > 0;

    /// <summary>Pitch as a (fractional) MIDI note number: 69 = A4 = 440 Hz.</summary>
    public double MidiPitch => 69 + 12 * Math.Log2(Frequency / 440.0);
}

/// <summary>
/// Follows the pitch of a single voice or instrument over time with the YIN algorithm
/// (de Cheveigné and Kawahara, 2002), which is good at avoiding the classic "one octave too low" mistake.
/// </summary>
/// <remarks>
/// The audio is first resampled to 16 kHz: plenty for voices and whistling (up to <see cref="MaxFrequency"/>),
/// and it makes the analysis several times faster than at 44.1 kHz.
/// </remarks>
public static class PitchTracker
{
    public const int AnalysisRate = 16000;
    public const double MinFrequency = 60;    // a low bass voice
    public const double MaxFrequency = 2000;  // high whistling
    public const double HopSeconds = 0.01;    // one frame every 10 ms

    // YIN's "absolute threshold": the first dip of the normalised difference below this is taken as the period.
    private const double Threshold = 0.15;
    // Frames clearer than this (1 - dip) count as pitched at all.
    private const double MinClarity = 0.6;

    public static IReadOnlyList<PitchFrame> Track(MonoAudio audio)
    {
        var samples = Resample(audio.Samples, audio.SampleRate, AnalysisRate);
        int maxLag = (int)(AnalysisRate / MinFrequency);
        int minLag = (int)(AnalysisRate / MaxFrequency);
        int window = maxLag; // integration window: one period of the lowest pitch
        int hop = (int)(AnalysisRate * HopSeconds);

        var difference = new double[maxLag + 1];
        var frames = new List<PitchFrame>();
        for (int start = 0; start + window + maxLag <= samples.Length; start += hop)
        {
            double loudness = Rms(samples, start, window + maxLag);
            double time = (start + (window + maxLag) / 2.0) / AnalysisRate;

            // Difference function: how different the signal is from itself shifted by each lag.
            for (int lag = 1; lag <= maxLag; lag++)
            {
                double sum = 0;
                for (int i = 0; i < window; i++)
                {
                    double d = samples[start + i] - samples[start + i + lag];
                    sum += d * d;
                }
                difference[lag] = sum;
            }

            // Cumulative mean normalisation: makes lag 0 not "win", and makes the values comparable to a threshold.
            difference[0] = 1;
            double running = 0;
            for (int lag = 1; lag <= maxLag; lag++)
            {
                running += difference[lag];
                difference[lag] = running == 0 ? 1 : difference[lag] * lag / running;
            }

            // First lag below the threshold (then walk down to the bottom of that dip); else the overall minimum.
            int best = -1;
            for (int lag = minLag; lag <= maxLag; lag++)
            {
                if (difference[lag] < Threshold)
                {
                    while (lag + 1 <= maxLag && difference[lag + 1] < difference[lag])
                        lag++;
                    best = lag;
                    break;
                }
            }
            if (best < 0)
            {
                best = minLag;
                for (int lag = minLag; lag <= maxLag; lag++)
                    if (difference[lag] < difference[best])
                        best = lag;
            }

            double clarity = 1 - Math.Clamp(difference[best], 0, 1);
            double period = Refine(difference, best, maxLag);
            double frequency = clarity >= MinClarity && loudness > 1e-4 ? AnalysisRate / period : 0;
            frames.Add(new PitchFrame(time, frequency, clarity, loudness));
        }
        return frames;
    }

    /// <summary>Parabolic interpolation around the chosen lag: pitch finer than whole samples.</summary>
    private static double Refine(double[] d, int lag, int maxLag)
    {
        if (lag <= 1 || lag >= maxLag)
            return lag;
        double a = d[lag - 1], b = d[lag], c = d[lag + 1];
        double denominator = a - 2 * b + c;
        return denominator == 0 ? lag : lag + 0.5 * (a - c) / denominator;
    }

    private static double Rms(float[] samples, int start, int count)
    {
        double sum = 0;
        for (int i = start; i < start + count; i++)
            sum += samples[i] * samples[i];
        return Math.Sqrt(sum / count);
    }

    /// <summary>
    /// Changes the sample rate. Downsampling first removes frequencies the new rate can't hold (a cascaded
    /// one-pole low-pass, run forwards and backwards so it doesn't shift the timing), then interpolates.
    /// </summary>
    public static float[] Resample(float[] input, int fromRate, int toRate)
    {
        if (fromRate == toRate)
            return input;
        var source = input;
        if (toRate < fromRate)
        {
            source = (float[])input.Clone();
            double cutoff = toRate * 0.45;
            double alpha = 1 - Math.Exp(-2 * Math.PI * cutoff / fromRate);
            for (int pass = 0; pass < 2; pass++)
            {
                LowPass(source, alpha, forward: true);
                LowPass(source, alpha, forward: false);
            }
        }
        int length = (int)((long)source.Length * toRate / fromRate);
        var output = new float[length];
        double step = (double)fromRate / toRate;
        for (int i = 0; i < length; i++)
        {
            double position = i * step;
            int index = (int)position;
            double fraction = position - index;
            float a = source[index], b = index + 1 < source.Length ? source[index + 1] : a;
            output[i] = (float)(a + (b - a) * fraction);
        }
        return output;
    }

    private static void LowPass(float[] samples, double alpha, bool forward)
    {
        double state = 0;
        for (int n = 0; n < samples.Length; n++)
        {
            int i = forward ? n : samples.Length - 1 - n;
            state += alpha * (samples[i] - state);
            samples[i] = (float)state;
        }
    }
}
