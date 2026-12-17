using BadBox.Core;

namespace BadBox.Audio;

/// <summary>One sounding note: an oscillator, an envelope, and a countdown to when the note is released.</summary>
internal sealed class Voice
{
    // Noise is clocked much faster than the note frequency so pitches in a normal range give useful noise.
    private const double NoiseClockMultiplier = 16.0;

    private readonly Waveform _waveform;
    private readonly float _gain;
    private readonly double _dt;
    private EnvelopeGenerator _envelope;
    private double _phase;
    private long _samplesUntilRelease;

    // 15-bit linear feedback shift register, as in classic sound chips.
    private ushort _lfsr = 0x7FFF;
    private float _noiseValue = 1f;

    public Voice(Channel channel, Instrument instrument, int pitch, long lengthSamples, int sampleRate)
    {
        Channel = channel;
        _waveform = instrument.Waveform;
        _gain = (float)(instrument.Volume);
        _envelope = new EnvelopeGenerator(instrument.Envelope, sampleRate);
        _samplesUntilRelease = Math.Max(1, lengthSamples);

        double frequency = Pitch.ToFrequency(pitch);
        if (_waveform == Waveform.Noise)
            frequency *= NoiseClockMultiplier;
        _dt = frequency / sampleRate;
    }

    public Channel Channel { get; }
    public bool IsFinished => _envelope.IsDone;

    public float Next()
    {
        if (_samplesUntilRelease > 0 && --_samplesUntilRelease == 0)
            _envelope.Release();

        float raw;
        if (_waveform == Waveform.Noise)
        {
            _phase += _dt;
            while (_phase >= 1.0)
            {
                _phase -= 1.0;
                int bit = (_lfsr ^ (_lfsr >> 1)) & 1;
                _lfsr = (ushort)((_lfsr >> 1) | (bit << 14));
                _noiseValue = (_lfsr & 1) == 0 ? 1f : -1f;
            }
            raw = _noiseValue;
        }
        else
        {
            raw = Oscillator.Sample(_waveform, _phase, _dt);
            _phase += _dt;
            if (_phase >= 1.0)
                _phase -= Math.Floor(_phase);
        }

        return raw * _envelope.Next() * _gain;
    }
}
