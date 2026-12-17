using BadBox.Core;

namespace BadBox.Audio.Effects;

/// <summary>
/// Mixes in a copy delayed by a slowly wobbling 7–19 ms. Left and right wobble out of step, which widens the sound.
/// </summary>
internal sealed class Chorus(int sampleRate)
{
    private readonly float[] _left = new float[NextPowerOfTwo(sampleRate / 20)];
    private readonly float[] _right = new float[NextPowerOfTwo(sampleRate / 20)];
    private int _write;
    private double _lfoPhase;

    public void Process(Span<float> left, Span<float> right, ChorusSettings settings)
    {
        int mask = _left.Length - 1;
        double lfoStep = settings.Rate / sampleRate;
        double baseDelay = 0.013 * sampleRate;
        double depth = Math.Clamp(settings.Depth, 0, 1) * 0.006 * sampleRate;
        float mix = (float)Math.Clamp(settings.Mix, 0, 1);

        for (int i = 0; i < left.Length; i++)
        {
            _left[_write] = left[i];
            _right[_write] = right[i];

            double lfo = 2 * Math.PI * _lfoPhase;
            float wetLeft = Read(_left, _write - (baseDelay + depth * Math.Sin(lfo)), mask);
            float wetRight = Read(_right, _write - (baseDelay + depth * Math.Sin(lfo + Math.PI / 2)), mask);
            left[i] += (wetLeft - left[i]) * mix;
            right[i] += (wetRight - right[i]) * mix;

            _write = (_write + 1) & mask;
            _lfoPhase += lfoStep;
            if (_lfoPhase >= 1)
                _lfoPhase -= 1;
        }
    }

    /// <summary>Reads between samples with linear interpolation (delay times aren't whole samples).</summary>
    private static float Read(float[] buffer, double position, int mask)
    {
        int index = (int)Math.Floor(position);
        float fraction = (float)(position - index);
        float a = buffer[index & mask], b = buffer[(index + 1) & mask];
        return a + (b - a) * fraction;
    }

    private static int NextPowerOfTwo(int n) => (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)n);
}
