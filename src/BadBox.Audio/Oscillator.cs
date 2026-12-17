using BadBox.Core;

namespace BadBox.Audio;

/// <summary>
/// Stateless waveform math. Phase runs from 0 to 1 over one cycle; <c>dt</c> is the phase increment per sample.
/// </summary>
/// <remarks>
/// Square, pulse and saw use PolyBLEP: a cheap trick that smooths the instant jumps of those waves so
/// they don't produce harsh aliasing ("digital fizz") at high pitches. Still sounds chippy, just cleaner.
/// </remarks>
public static class Oscillator
{
    public static float Sample(Waveform waveform, double phase, double dt) => waveform switch
    {
        Waveform.Square => Pulse(phase, dt, 0.5),
        Waveform.Pulse25 => Pulse(phase, dt, 0.25),
        Waveform.Pulse12 => Pulse(phase, dt, 0.125),
        Waveform.Triangle => (float)(1.0 - 4.0 * Math.Abs(phase - 0.5)),
        Waveform.Saw => (float)(2.0 * phase - 1.0 - PolyBlep(phase, dt)),
        Waveform.Sine => (float)Math.Sin(2.0 * Math.PI * phase),
        _ => 0f, // Noise is stateful and handled by Voice.
    };

    private static float Pulse(double phase, double dt, double duty)
    {
        double value = phase < duty ? 1.0 : -1.0;
        value += PolyBlep(phase, dt);
        value -= PolyBlep((phase - duty + 1.0) % 1.0, dt);
        return (float)value;
    }

    private static double PolyBlep(double t, double dt)
    {
        if (t < dt)
        {
            t /= dt;
            return t + t - t * t - 1.0;
        }
        if (t > 1.0 - dt)
        {
            t = (t - 1.0) / dt;
            return t * t + t + t + 1.0;
        }
        return 0.0;
    }
}
