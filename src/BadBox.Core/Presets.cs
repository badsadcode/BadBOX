namespace BadBox.Core;

/// <summary>A named instrument to start from.</summary>
public sealed record Preset(string Name, string Category, Instrument Instrument)
{
    public override string ToString() => $"{Category}: {Name}";
}

/// <summary>
/// The presets that ship with BadBox. Each access builds fresh instruments, so applying one can't
/// accidentally change the library.
/// </summary>
public static class BuiltInPresets
{
    public static IReadOnlyList<Preset> All =>
    [
        // ---- Leads ----
        new("Square Lead", "Lead", Chip(Waveform.Square, i =>
        {
            i.Vibrato = new VibratoSettings { Depth = 18, Rate = 5.5, Delay = 0.25 };
            i.Effects.Delay = new DelaySettings { Enabled = true, Beats = 0.75, Feedback = 0.3, Mix = 0.2 };
        })),
        new("Thin Pulse", "Lead", Chip(Waveform.Pulse12, i =>
        {
            i.Envelope = Env(0.003, 0.2, 0.5, 0.1);
            i.Vibrato = new VibratoSettings { Depth = 12, Rate = 6, Delay = 0.15 };
        })),
        new("Saw Lead", "Lead", Chip(Waveform.Saw, i =>
        {
            i.Volume = 0.6;
            i.Unison = new UnisonSettings { Voices = 2, Spread = 10 };
            i.Glide = 0.04;
            i.Filter = new FilterSettings { Mode = FilterMode.LowPass, Cutoff = 2500, Resonance = 0.3, EnvelopeAmount = 1.5,
                Envelope = Env(0.005, 0.25, 0.3, 0.2) };
            i.Effects.Reverb = new ReverbSettings { Enabled = true, Size = 0.5, Mix = 0.15 };
        })),
        new("Chip Arp", "Lead", Chip(Waveform.Pulse25, i => i.Envelope = Env(0.001, 0.08, 0.3, 0.03))),

        // ---- Bass ----
        new("Triangle Bass", "Bass", Chip(Waveform.Triangle, i =>
        {
            i.Volume = 0.95;
            i.Envelope = Env(0.003, 0.1, 0.8, 0.05);
        })),
        new("FM Bass", "Bass", Fm(FmAlgorithm.Serial, i =>
        {
            i.Fm.Operators[0] = Op(1, 1);
            i.Fm.Operators[1] = Op(1, 0.7, decay: 0.25);
            i.Fm.Operators[2] = Op(2, 0.2, decay: 0.1);
            i.Envelope = Env(0.002, 0.3, 0.7, 0.06);
        })),
        new("Acid Bass", "Bass", Chip(Waveform.Saw, i =>
        {
            i.Volume = 0.7;
            i.Glide = 0.06;
            i.Envelope = Env(0.002, 0.2, 0.6, 0.05);
            i.Filter = new FilterSettings { Mode = FilterMode.LowPass, Cutoff = 250, Resonance = 0.8, EnvelopeAmount = 3.5,
                Envelope = Env(0.002, 0.2, 0, 0.1) };
            i.Effects.Distortion = new DistortionSettings { Enabled = true, Drive = 0.3, Mix = 0.7 };
        })),

        // ---- Pads ----
        new("Soft Pad", "Pad", Chip(Waveform.Saw, i =>
        {
            i.Volume = 0.5;
            i.Envelope = Env(0.6, 0.5, 0.8, 1.2);
            i.Unison = new UnisonSettings { Voices = 3, Spread = 18 };
            i.Filter = new FilterSettings { Mode = FilterMode.LowPass, Cutoff = 1200, Resonance = 0.1 };
            i.Effects.Chorus = new ChorusSettings { Enabled = true, Rate = 0.5, Depth = 0.6, Mix = 0.5 };
            i.Effects.Reverb = new ReverbSettings { Enabled = true, Size = 0.8, Damping = 0.5, Mix = 0.4 };
        })),
        new("Glass Pad", "Pad", Fm(FmAlgorithm.TwoPairs, i =>
        {
            i.Volume = 0.5;
            i.Fm.Operators[0] = Op(1, 0.8);
            i.Fm.Operators[1] = Op(2, 0.25);
            i.Fm.Operators[2] = Op(2, 0.5);
            i.Fm.Operators[3] = Op(5, 0.15, decay: 1.5);
            i.Envelope = Env(0.4, 0.8, 0.7, 1.5);
            i.Effects.Chorus = new ChorusSettings { Enabled = true, Rate = 0.3, Depth = 0.4, Mix = 0.4 };
            i.Effects.Reverb = new ReverbSettings { Enabled = true, Size = 0.85, Mix = 0.45 };
        })),

        // ---- Keys and plucks ----
        new("E-Piano", "Keys", Fm(FmAlgorithm.TwoPairs, i =>
        {
            i.Fm.Operators[0] = Op(1, 1);
            i.Fm.Operators[1] = Op(1, 0.35, decay: 1.2);
            i.Fm.Operators[2] = Op(1, 0.4);
            i.Fm.Operators[3] = Op(14, 0.12, decay: 0.15);
            i.Envelope = Env(0.002, 1.5, 0.3, 0.3);
            i.Effects.Chorus = new ChorusSettings { Enabled = true, Rate = 0.6, Depth = 0.3, Mix = 0.3 };
        })),
        new("Bell", "Keys", Fm(FmAlgorithm.Serial, i =>
        {
            i.Fm.Operators[0] = Op(1, 1);
            i.Fm.Operators[1] = Op(3.5, 0.5, decay: 2);
            i.Envelope = Env(0.001, 2.5, 0, 1.5);
            i.Effects.Reverb = new ReverbSettings { Enabled = true, Size = 0.7, Mix = 0.3 };
        })),
        new("Pluck", "Pluck", Chip(Waveform.Square, i =>
        {
            i.Envelope = Env(0.001, 0.35, 0, 0.15);
            i.Filter = new FilterSettings { Mode = FilterMode.LowPass, Cutoff = 600, Resonance = 0.25, EnvelopeAmount = 4,
                Envelope = Env(0.001, 0.15, 0, 0.1) };
        })),
        new("Harp", "Pluck", Chip(Waveform.Triangle, i =>
        {
            i.Envelope = Env(0.001, 0.8, 0, 0.6);
            i.Effects.Reverb = new ReverbSettings { Enabled = true, Size = 0.6, Mix = 0.3 };
        })),

        // ---- Drums (try them around C2–C4) ----
        new("Kick", "Drums", Chip(Waveform.Sine, i =>
        {
            i.Volume = 1;
            i.Envelope = Env(0.001, 0.3, 0, 0.05);
            i.PitchEnvelope = new PitchEnvelopeSettings { Amount = 36, Decay = 0.07 };
            i.Effects.Distortion = new DistortionSettings { Enabled = true, Drive = 0.25, Mix = 1 };
        })),
        new("Snare", "Drums", Chip(Waveform.Noise, i =>
        {
            i.Volume = 0.8;
            i.Envelope = Env(0.001, 0.16, 0, 0.05);
            i.Filter = new FilterSettings { Mode = FilterMode.BandPass, Cutoff = 2200, Resonance = 0.15 };
        })),
        new("Closed Hat", "Drums", Chip(Waveform.Noise, i =>
        {
            i.Volume = 0.55;
            i.Envelope = Env(0.001, 0.05, 0, 0.02);
            i.Filter = new FilterSettings { Mode = FilterMode.HighPass, Cutoff = 7000, Resonance = 0.1 };
        })),
        new("Open Hat", "Drums", Chip(Waveform.MetalNoise, i =>
        {
            i.Volume = 0.45;
            i.Envelope = Env(0.001, 0.35, 0, 0.1);
            i.Filter = new FilterSettings { Mode = FilterMode.HighPass, Cutoff = 6000, Resonance = 0.1 };
        })),
        new("Tom", "Drums", Chip(Waveform.Triangle, i =>
        {
            i.Volume = 1;
            i.Envelope = Env(0.001, 0.3, 0, 0.08);
            i.PitchEnvelope = new PitchEnvelopeSettings { Amount = 12, Decay = 0.15 };
        })),

        // ---- Effects ----
        new("Laser", "FX", Chip(Waveform.Square, i =>
        {
            i.Envelope = Env(0.001, 0.3, 0, 0.05);
            i.PitchEnvelope = new PitchEnvelopeSettings { Amount = -36, Decay = 0.3 };
        })),
        new("Crushed Lead", "FX", Chip(Waveform.Saw, i =>
        {
            i.Volume = 0.6;
            i.Effects.Bitcrush = new BitcrushSettings { Enabled = true, Bits = 5, Downsample = 6 };
        })),
        new("Space Echo", "FX", Chip(Waveform.Pulse25, i =>
        {
            i.Volume = 0.6;
            i.Envelope = Env(0.002, 0.2, 0.2, 0.2);
            i.Effects.Delay = new DelaySettings { Enabled = true, Beats = 0.75, Feedback = 0.6, Mix = 0.45, PingPong = true };
            i.Effects.Reverb = new ReverbSettings { Enabled = true, Size = 0.9, Damping = 0.3, Mix = 0.35 };
        })),
    ];

    /// <summary>The preset with this name (a fresh copy), or null.</summary>
    public static Instrument? Get(string name) => All.FirstOrDefault(p => p.Name == name)?.Instrument;

    private static Instrument Chip(Waveform waveform, Action<Instrument> setup)
    {
        var instrument = new Instrument { Type = InstrumentType.Chip, Waveform = waveform };
        setup(instrument);
        return instrument;
    }

    private static Instrument Fm(FmAlgorithm algorithm, Action<Instrument> setup)
    {
        var instrument = new Instrument { Type = InstrumentType.Fm };
        instrument.Fm.Algorithm = algorithm;
        for (int i = 0; i < FmSettings.OperatorCount; i++)
            instrument.Fm.Operators[i] = Op(1, 0);
        setup(instrument);
        return instrument;
    }

    private static FmOperator Op(double ratio, double level, double decay = 0) => new() { Ratio = ratio, Level = level, Decay = decay };

    private static Envelope Env(double attack, double decay, double sustain, double release) =>
        new() { Attack = attack, Decay = decay, Sustain = sustain, Release = release };
}
