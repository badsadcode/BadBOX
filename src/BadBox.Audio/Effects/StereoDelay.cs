using BadBox.Core;

namespace BadBox.Audio.Effects;

/// <summary>Tempo-synced echo, optionally bouncing between left and right ("ping-pong").</summary>
internal sealed class StereoDelay(int sampleRate)
{
    public const double MaxSeconds = 2.0;

    private readonly float[] _left = new float[(int)(MaxSeconds * sampleRate) + 1];
    private readonly float[] _right = new float[(int)(MaxSeconds * sampleRate) + 1];
    private int _write;

    public void Process(Span<float> left, Span<float> right, DelaySettings settings, double tempo)
    {
        double seconds = Math.Min(MaxSeconds, settings.Beats * 60.0 / tempo);
        int delay = Math.Max(1, (int)(seconds * sampleRate));
        float feedback = (float)Math.Clamp(settings.Feedback, 0, 0.95);
        float mix = (float)Math.Clamp(settings.Mix, 0, 1);
        int length = _left.Length;

        for (int i = 0; i < left.Length; i++)
        {
            int read = _write - delay;
            if (read < 0)
                read += length;
            float echoLeft = _left[read], echoRight = _right[read];

            if (settings.PingPong)
            {
                // New sound enters on the left; each echo crosses to the other side.
                _left[_write] = Flush((left[i] + right[i]) * 0.5f + echoRight * feedback);
                _right[_write] = Flush(echoLeft * feedback);
            }
            else
            {
                _left[_write] = Flush(left[i] + echoLeft * feedback);
                _right[_write] = Flush(right[i] + echoRight * feedback);
            }

            left[i] += echoLeft * mix;
            right[i] += echoRight * mix;
            if (++_write == length)
                _write = 0;
        }
    }

    // Echoes fading forever would end up as "denormal" floats, which are very slow to compute with.
    private static float Flush(float value) => Math.Abs(value) < 1e-15f ? 0f : value;
}
