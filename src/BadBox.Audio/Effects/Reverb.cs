using BadBox.Core;

namespace BadBox.Audio.Effects;

/// <summary>
/// Room reverb based on "Freeverb" (Jezar at Dreampoint, public domain): eight parallel comb filters
/// feeding four all-pass filters per side, with slightly different lengths left and right for width.
/// </summary>
internal sealed class Reverb
{
    // Delay lengths in samples at 44.1 kHz, from the original Freeverb.
    private static readonly int[] CombTunings = [1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617];
    private static readonly int[] AllPassTunings = [556, 441, 341, 225];
    private const int StereoSpread = 23;
    private const float InputGain = 0.015f;
    private const float WetGain = 3f;

    private readonly Comb[] _combsLeft, _combsRight;
    private readonly AllPass[] _allPassLeft, _allPassRight;

    public Reverb(int sampleRate)
    {
        double scale = sampleRate / 44100.0;
        int Scaled(int samples) => Math.Max(1, (int)(samples * scale));
        _combsLeft = [.. CombTunings.Select(t => new Comb(Scaled(t)))];
        _combsRight = [.. CombTunings.Select(t => new Comb(Scaled(t + StereoSpread)))];
        _allPassLeft = [.. AllPassTunings.Select(t => new AllPass(Scaled(t)))];
        _allPassRight = [.. AllPassTunings.Select(t => new AllPass(Scaled(t + StereoSpread)))];
    }

    public void Process(Span<float> left, Span<float> right, ReverbSettings settings)
    {
        float feedback = (float)(Math.Clamp(settings.Size, 0, 1) * 0.28 + 0.7);
        float damping = (float)(Math.Clamp(settings.Damping, 0, 1) * 0.4);
        float mix = (float)Math.Clamp(settings.Mix, 0, 1);

        for (int i = 0; i < left.Length; i++)
        {
            float input = (left[i] + right[i]) * InputGain;
            float outLeft = 0, outRight = 0;
            for (int c = 0; c < _combsLeft.Length; c++)
            {
                outLeft += _combsLeft[c].Process(input, feedback, damping);
                outRight += _combsRight[c].Process(input, feedback, damping);
            }
            for (int a = 0; a < _allPassLeft.Length; a++)
            {
                outLeft = _allPassLeft[a].Process(outLeft);
                outRight = _allPassRight[a].Process(outRight);
            }
            left[i] = left[i] * (1 - mix * 0.5f) + outLeft * WetGain * mix;
            right[i] = right[i] * (1 - mix * 0.5f) + outRight * WetGain * mix;
        }
    }

    /// <summary>A delay line feeding back into itself through a gentle low-pass ("damping").</summary>
    private sealed class Comb(int length)
    {
        private readonly float[] _buffer = new float[length];
        private int _index;
        private float _store;

        public float Process(float input, float feedback, float damping)
        {
            float output = _buffer[_index];
            _store = output * (1 - damping) + _store * damping;
            if (Math.Abs(_store) < 1e-15f) _store = 0; // avoid slow denormal floats in long tails
            _buffer[_index] = input + _store * feedback;
            if (++_index == _buffer.Length)
                _index = 0;
            return output;
        }
    }

    /// <summary>Smears echoes into a dense wash without changing the overall tone.</summary>
    private sealed class AllPass(int length)
    {
        private readonly float[] _buffer = new float[length];
        private int _index;

        public float Process(float input)
        {
            float buffered = _buffer[_index];
            float output = buffered - input;
            float next = input + buffered * 0.5f;
            _buffer[_index] = Math.Abs(next) < 1e-15f ? 0 : next;
            if (++_index == _buffer.Length)
                _index = 0;
            return output;
        }
    }
}
