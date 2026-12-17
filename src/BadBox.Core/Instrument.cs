namespace BadBox.Core;

/// <summary>
/// How a channel sounds: the full synthesizer patch, including its effects. Presets are instruments.
/// Signal path for each note: oscillator (chip or FM) → filter → amp envelope; then per channel:
/// distortion → bitcrush → pan → chorus → delay → reverb → channel volume.
/// </summary>
/// <remarks>
/// Every part has defaults that leave the sound unchanged (filter off, effects off, no vibrato…), so older
/// songs load unchanged and new settings don't need file migrations.
/// </remarks>
public sealed class Instrument
{
    public const int CustomWaveLength = 32;

    public InstrumentType Type { get; set; } = InstrumentType.Chip;
    public Waveform Waveform { get; set; } = Waveform.Square;

    /// <summary>One cycle of the drawn waveform, values -1..1. Used when <see cref="Waveform"/> is Custom.</summary>
    public float[] CustomWave { get; set; } = DefaultCustomWave();

    public FmSettings Fm { get; set; } = new();

    /// <summary>Amplitude envelope.</summary>
    public Envelope Envelope { get; set; } = new();

    /// <summary>Linear gain, 0 to 1.</summary>
    public double Volume { get; set; } = 0.8;

    /// <summary>Pitch offset in cents (1/100 of a semitone), -100 to +100.</summary>
    public double Detune { get; set; }

    public UnisonSettings Unison { get; set; } = new();
    public VibratoSettings Vibrato { get; set; } = new();

    /// <summary>Seconds each new note takes to slide from the channel's previous note. 0 = no glide.</summary>
    public double Glide { get; set; }

    public PitchEnvelopeSettings PitchEnvelope { get; set; } = new();
    public FilterSettings Filter { get; set; } = new();
    public EffectSettings Effects { get; set; } = new();

    public Instrument Clone() => new()
    {
        Type = Type,
        Waveform = Waveform,
        CustomWave = (float[])CustomWave.Clone(),
        Fm = Fm.Clone(),
        Envelope = Envelope.Clone(),
        Volume = Volume,
        Detune = Detune,
        Unison = Unison.Clone(),
        Vibrato = Vibrato.Clone(),
        Glide = Glide,
        PitchEnvelope = PitchEnvelope.Clone(),
        Filter = Filter.Clone(),
        Effects = Effects.Clone(),
    };

    /// <summary>Clamps everything to valid ranges (after loading files that may be hand-edited or corrupt).</summary>
    public void Normalize()
    {
        Volume = Math.Clamp(Volume, 0, 1);
        Detune = Math.Clamp(Detune, -100, 100);
        Glide = Math.Clamp(Glide, 0, 2);
        if (CustomWave is not { Length: CustomWaveLength })
            CustomWave = DefaultCustomWave();
        for (int i = 0; i < CustomWave.Length; i++)
            CustomWave[i] = float.IsFinite(CustomWave[i]) ? Math.Clamp(CustomWave[i], -1f, 1f) : 0f;
        Unison.Voices = Math.Clamp(Unison.Voices, 1, UnisonSettings.MaxVoices);
        Unison.Spread = Math.Clamp(Unison.Spread, 0, 100);
        Filter.Cutoff = Math.Clamp(Filter.Cutoff, FilterSettings.MinCutoff, FilterSettings.MaxCutoff);
        Filter.Resonance = Math.Clamp(Filter.Resonance, 0, 1);
        Filter.EnvelopeAmount = Math.Clamp(Filter.EnvelopeAmount, -6, 6);
        if (Fm.Operators is not { Length: FmSettings.OperatorCount })
            Fm.Operators = new FmSettings().Operators;
        Effects.Delay.Feedback = Math.Clamp(Effects.Delay.Feedback, 0, 0.95);
        Effects.Bitcrush.Bits = Math.Clamp(Effects.Bitcrush.Bits, 1, 16);
        Effects.Bitcrush.Downsample = Math.Clamp(Effects.Bitcrush.Downsample, 1, 32);
    }

    /// <summary>A sine wave, so switching to Custom starts from something smooth to draw over.</summary>
    public static float[] DefaultCustomWave() =>
        [.. Enumerable.Range(0, CustomWaveLength).Select(i => (float)Math.Round(Math.Sin(2 * Math.PI * i / CustomWaveLength), 3))];
}

/// <summary>Several slightly detuned copies of each note, for a thicker sound.</summary>
public sealed class UnisonSettings
{
    public const int MaxVoices = 4;

    /// <summary>1 = off.</summary>
    public int Voices { get; set; } = 1;

    /// <summary>Total detune between the lowest and highest copy, in cents.</summary>
    public double Spread { get; set; } = 15;

    public UnisonSettings Clone() => (UnisonSettings)MemberwiseClone();
}

/// <summary>Pitch wobble.</summary>
public sealed class VibratoSettings
{
    /// <summary>How far the pitch swings up and down, in cents. 0 = off.</summary>
    public double Depth { get; set; }

    /// <summary>Wobbles per second.</summary>
    public double Rate { get; set; } = 5.5;

    /// <summary>Seconds after the note starts before vibrato fades in.</summary>
    public double Delay { get; set; } = 0.2;

    public VibratoSettings Clone() => (VibratoSettings)MemberwiseClone();
}

/// <summary>A pitch sweep at the start of each note, e.g. a kick drum dropping from high to low.</summary>
public sealed class PitchEnvelopeSettings
{
    /// <summary>Starting offset in semitones (positive = starts higher). 0 = off.</summary>
    public double Amount { get; set; }

    /// <summary>Seconds to slide back to the note's own pitch.</summary>
    public double Decay { get; set; } = 0.1;

    public PitchEnvelopeSettings Clone() => (PitchEnvelopeSettings)MemberwiseClone();
}

public enum FilterMode { Off, LowPass, HighPass, BandPass }

/// <summary>A resonant filter on each note, with its own envelope moving the cutoff.</summary>
public sealed class FilterSettings
{
    public const double MinCutoff = 20, MaxCutoff = 20000;

    public FilterMode Mode { get; set; } = FilterMode.Off;

    /// <summary>Cutoff frequency in Hz.</summary>
    public double Cutoff { get; set; } = 2000;

    /// <summary>0 = gentle, 1 = sharp peak at the cutoff (nearly whistling).</summary>
    public double Resonance { get; set; } = 0.2;

    /// <summary>How far the envelope moves the cutoff at its peak, in octaves (negative = downwards).</summary>
    public double EnvelopeAmount { get; set; }

    public Envelope Envelope { get; set; } = new() { Attack = 0.002, Decay = 0.3, Sustain = 0, Release = 0.1 };

    public FilterSettings Clone() => new()
    {
        Mode = Mode, Cutoff = Cutoff, Resonance = Resonance, EnvelopeAmount = EnvelopeAmount, Envelope = Envelope.Clone(),
    };
}
