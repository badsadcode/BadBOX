using BadBox.Core;

namespace BadBox.Audio.Effects;

/// <summary>Lowers bit depth (coarser volume steps) and sample rate (holding each sample N times).</summary>
internal sealed class Bitcrusher
{
    private int _counter;
    private float _held;

    public void Process(Span<float> mono, BitcrushSettings settings)
    {
        float levels = MathF.Pow(2, Math.Clamp(settings.Bits, 1, 16) - 1);
        int downsample = Math.Clamp(settings.Downsample, 1, 32);
        for (int i = 0; i < mono.Length; i++)
        {
            if (_counter == 0)
                _held = MathF.Round(mono[i] * levels) / levels;
            _counter = (_counter + 1) % downsample;
            mono[i] = _held;
        }
    }
}
