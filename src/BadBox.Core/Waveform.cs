namespace BadBox.Core;

/// <summary>The basic oscillator shapes an instrument can use.</summary>
public enum Waveform
{
    Square,
    /// <summary>Pulse wave with 25% duty cycle: thinner, nasal.</summary>
    Pulse25,
    /// <summary>Pulse wave with 12.5% duty cycle: very thin, buzzy.</summary>
    Pulse12,
    Triangle,
    Saw,
    Sine,
    /// <summary>Pseudo-random noise from a shift register. Pitch changes the noise "colour". Good for drums.</summary>
    Noise,
}
