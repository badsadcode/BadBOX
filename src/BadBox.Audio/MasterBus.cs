namespace BadBox.Audio;

/// <summary>
/// The last stage before the speakers: master volume, then a peak limiter so loud moments get
/// turned down smoothly instead of distorting. A hard clamp afterwards is the final safety net.
/// </summary>
public sealed class MasterBus(int sampleRate)
{
    /// <summary>
    /// Fixed gain so several channels at full volume don't constantly hit the limiter.
    /// At the default master volume (0.8) this gives the same loudness the mono engine had.
    /// </summary>
    private const float Headroom = 0.75f;

    private const float Threshold = 0.95f;

    // How quickly the limiter lets go after a peak: ~150 ms.
    private readonly float _release = (float)Math.Exp(-1.0 / (0.15 * sampleRate));
    private float _envelope;

    /// <param name="limit">
    /// False skips the limiter and the final clamp: used for stems, so they add up exactly to the mix.
    /// </param>
    public void Process(Span<float> stereo, float masterVolume, bool limit = true)
    {
        float gain = Headroom * Math.Clamp(masterVolume, 0f, 1f);
        for (int i = 0; i + 1 < stereo.Length; i += 2)
        {
            float left = stereo[i] * gain;
            float right = stereo[i + 1] * gain;

            if (!limit)
            {
                stereo[i] = left;
                stereo[i + 1] = right;
                continue;
            }

            float peak = Math.Max(Math.Abs(left), Math.Abs(right));
            _envelope = Math.Max(peak, _envelope * _release);
            if (_envelope > Threshold)
            {
                float reduction = Threshold / _envelope;
                left *= reduction;
                right *= reduction;
            }

            stereo[i] = Math.Clamp(left, -1f, 1f);
            stereo[i + 1] = Math.Clamp(right, -1f, 1f);
        }
    }
}
