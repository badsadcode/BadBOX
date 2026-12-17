namespace BadBox.Core;

/// <summary>
/// The instrument's effects. The order is fixed: distortion → bitcrush → (pan) → chorus → delay → reverb.
/// A fixed chain is less flexible than a free-form rack but much simpler to use and to get right.
/// </summary>
public sealed class EffectSettings
{
    public DistortionSettings Distortion { get; set; } = new();
    public BitcrushSettings Bitcrush { get; set; } = new();
    public ChorusSettings Chorus { get; set; } = new();
    public DelaySettings Delay { get; set; } = new();
    public ReverbSettings Reverb { get; set; } = new();

    public bool AnyEnabled => Distortion.Enabled || Bitcrush.Enabled || Chorus.Enabled || Delay.Enabled || Reverb.Enabled;

    public EffectSettings Clone() => new()
    {
        Distortion = Distortion.Clone(),
        Bitcrush = Bitcrush.Clone(),
        Chorus = Chorus.Clone(),
        Delay = Delay.Clone(),
        Reverb = Reverb.Clone(),
    };
}

public sealed class DistortionSettings
{
    public bool Enabled { get; set; }

    /// <summary>0 = gentle warmth, 1 = heavily overdriven.</summary>
    public double Drive { get; set; } = 0.4;

    /// <summary>0 = dry only, 1 = distorted only.</summary>
    public double Mix { get; set; } = 1;

    public DistortionSettings Clone() => (DistortionSettings)MemberwiseClone();
}

public sealed class BitcrushSettings
{
    public bool Enabled { get; set; }

    /// <summary>Bit depth, 1 to 16. Fewer bits = grittier.</summary>
    public int Bits { get; set; } = 6;

    /// <summary>Keep only every Nth sample (1 = off). Higher = more aliased, "lo-fi".</summary>
    public int Downsample { get; set; } = 4;

    public BitcrushSettings Clone() => (BitcrushSettings)MemberwiseClone();
}

public sealed class ChorusSettings
{
    public bool Enabled { get; set; }

    /// <summary>LFO speed in Hz.</summary>
    public double Rate { get; set; } = 0.8;

    /// <summary>0 to 1.</summary>
    public double Depth { get; set; } = 0.5;

    public double Mix { get; set; } = 0.5;

    public ChorusSettings Clone() => (ChorusSettings)MemberwiseClone();
}

public sealed class DelaySettings
{
    /// <summary>Delay times offered in the editor, in beats: 1/16, 1/8 triplet, 1/8, dotted 1/8, 1/4, dotted 1/4, 1/2.</summary>
    public static IReadOnlyList<double> BeatChoices { get; } = [0.25, 1 / 3.0, 0.5, 0.75, 1, 1.5, 2];

    public bool Enabled { get; set; }

    /// <summary>Echo spacing in beats, so it follows the tempo.</summary>
    public double Beats { get; set; } = 0.75;

    /// <summary>How much of each echo comes back again, 0 to 0.95.</summary>
    public double Feedback { get; set; } = 0.35;

    public double Mix { get; set; } = 0.3;

    /// <summary>Echoes bounce between left and right.</summary>
    public bool PingPong { get; set; } = true;

    public DelaySettings Clone() => (DelaySettings)MemberwiseClone();
}

public sealed class ReverbSettings
{
    public bool Enabled { get; set; }

    /// <summary>Room size, 0 to 1.</summary>
    public double Size { get; set; } = 0.6;

    /// <summary>How quickly high frequencies die away in the tail, 0 to 1.</summary>
    public double Damping { get; set; } = 0.4;

    public double Mix { get; set; } = 0.25;

    public ReverbSettings Clone() => (ReverbSettings)MemberwiseClone();
}
