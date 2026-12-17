namespace BadBox.Core;

/// <summary>The oscillator shapes a chip instrument can use.</summary>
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
    /// <summary>Pseudo-random noise from a long shift register. Pitch changes the noise "colour". Snares, hats.</summary>
    Noise,
    /// <summary>Noise from a very short shift register: repeats quickly, so it sounds pitched and metallic.</summary>
    MetalNoise,
    /// <summary>A hand-drawn single cycle: <see cref="Instrument.CustomWave"/>.</summary>
    Custom,
}

public enum InstrumentType
{
    /// <summary>One oscillator with a classic waveform (or a drawn one).</summary>
    Chip,
    /// <summary>Four sine operators modulating each other: bells, electric pianos, punchy basses.</summary>
    Fm,
}
