using BadBox.Core;

namespace BadBox.Audio.Effects;

/// <summary>Soft-clipping overdrive. Stateless.</summary>
internal static class Distortion
{
    public static void Process(Span<float> mono, DistortionSettings settings)
    {
        // Drive 0..1 maps to 1x..30x gain on a curve, so the low end of the slider stays usable.
        float drive = 1f + 29f * (float)(settings.Drive * settings.Drive);
        float normalize = 1f / MathF.Tanh(drive); // a full-scale input stays full scale
        float mix = (float)settings.Mix;
        for (int i = 0; i < mono.Length; i++)
        {
            float dry = mono[i];
            float wet = MathF.Tanh(dry * drive) * normalize;
            mono[i] = dry + (wet - dry) * mix;
        }
    }
}
