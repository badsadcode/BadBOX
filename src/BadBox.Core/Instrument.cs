namespace BadBox.Core;

/// <summary>How a channel sounds.</summary>
public sealed class Instrument
{
    public Waveform Waveform { get; set; } = Waveform.Square;
    public Envelope Envelope { get; set; } = new();

    /// <summary>Linear gain, 0 to 1.</summary>
    public double Volume { get; set; } = 0.8;
}
