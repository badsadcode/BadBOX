namespace BadBox.Core;

/// <summary>How a channel sounds: the synthesizer settings, before the channel's volume and pan.</summary>
public sealed class Instrument
{
    public Waveform Waveform { get; set; } = Waveform.Square;
    public Envelope Envelope { get; set; } = new();

    /// <summary>Linear gain, 0 to 1.</summary>
    public double Volume { get; set; } = 0.8;

    /// <summary>Pitch offset in cents (1/100 of a semitone), -100 to +100.</summary>
    public double Detune { get; set; }

    public Instrument Clone() => new()
    {
        Waveform = Waveform,
        Envelope = Envelope.Clone(),
        Volume = Volume,
        Detune = Detune,
    };
}
