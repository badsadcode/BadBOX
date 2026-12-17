using BadBox.Core;

namespace BadBox.Audio;

/// <summary>
/// A resonant 12 dB/octave filter (the "topology-preserving" state variable filter by A. Zavalishin).
/// Stays stable while its cutoff moves every few samples, which a filter envelope needs.
/// </summary>
internal struct StateVariableFilter
{
    private double _ic1, _ic2;   // the two integrator states
    private double _a1, _a2, _a3, _k;
    private FilterMode _mode;

    public void Configure(FilterMode mode, double cutoffHz, double resonance, int sampleRate)
    {
        _mode = mode;
        double cutoff = Math.Clamp(cutoffHz, 20, sampleRate * 0.45);
        double g = Math.Tan(Math.PI * cutoff / sampleRate);
        _k = 2 - 1.96 * Math.Clamp(resonance, 0, 1); // 2 = no resonance; near 0 = sharp peak
        _a1 = 1 / (1 + g * (g + _k));
        _a2 = g * _a1;
        _a3 = g * _a2;

        // Flush tiny values: decaying states would otherwise reach "denormal" floats, which are very slow.
        if (Math.Abs(_ic1) < 1e-15) _ic1 = 0;
        if (Math.Abs(_ic2) < 1e-15) _ic2 = 0;
    }

    public float Process(float input)
    {
        double v3 = input - _ic2;
        double v1 = _a1 * _ic1 + _a2 * v3;   // band-pass
        double v2 = _ic2 + _a2 * _ic1 + _a3 * v3; // low-pass
        _ic1 = 2 * v1 - _ic1;
        _ic2 = 2 * v2 - _ic2;

        return _mode switch
        {
            FilterMode.LowPass => (float)v2,
            FilterMode.HighPass => (float)(input - _k * v1 - v2),
            FilterMode.BandPass => (float)(_k * v1), // scaled so the peak stays at unity gain
            _ => input,
        };
    }
}
