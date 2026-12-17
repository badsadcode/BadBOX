namespace BadBox.Core;

/// <summary>ADSR volume envelope. Times are in seconds, <see cref="Sustain"/> is a level from 0 to 1.</summary>
public sealed class Envelope
{
    public double Attack { get; set; } = 0.005;
    public double Decay { get; set; } = 0.1;
    public double Sustain { get; set; } = 0.7;
    public double Release { get; set; } = 0.08;

    public Envelope Clone() => (Envelope)MemberwiseClone();
}
