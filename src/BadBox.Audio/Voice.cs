using BadBox.Core;

namespace BadBox.Audio;

/// <summary>
/// One sounding note (or one copy of it, with unison): oscillator (chip or FM) → filter → amp envelope.
/// </summary>
/// <remarks>
/// Pitch (glide, pitch envelope, vibrato) and filter cutoff change smoothly over a note, but recalculating them
/// every sample is wasteful, so they're updated every <see cref="ControlInterval"/> samples (~0.4 ms).
/// The instrument passed in must be a frozen copy: the audio thread reads it without locks.
/// </remarks>
internal sealed class Voice
{
    private const int ControlInterval = 16;

    // Noise is clocked much faster than the note frequency so pitches in a normal range give useful noise.
    private const double NoiseClockMultiplier = 16.0;

    // How strongly an FM modulator at level 1 bends its target's phase, in cycles.
    private const double FmIndex = 1.5;

    private readonly Instrument _instrument;
    private readonly int _sampleRate;
    private readonly double _secondsPerSample;
    private readonly double _basePitch;   // note + detune + unison offset, in semitones (MIDI scale)
    private readonly double _glideFrom;   // semitones above/below the note where a glide starts
    private readonly float _gain;
    private readonly bool _filtered;

    private EnvelopeGenerator _amp;
    private EnvelopeGenerator _filterEnvelope;
    private StateVariableFilter _filter;
    private long _samplesUntilRelease;
    private int _controlCountdown;
    private double _time;

    private double _phase;
    private double _dt;

    // Noise: 15-bit linear feedback shift register, as in classic sound chips.
    private ushort _lfsr = 0x7FFF;
    private float _noiseValue = 1f;

    // FM: per-operator phase and current amplitude; operator 4's last outputs for feedback.
    private readonly double[] _opPhase = new double[FmSettings.OperatorCount];
    private readonly double[] _opAmp = new double[FmSettings.OperatorCount];
    private double _feedback1, _feedback2;

    /// <param name="instrument">Frozen copy of the instrument.</param>
    /// <param name="pitch">MIDI note.</param>
    /// <param name="glideFromPitch">Pitch to slide from (the channel's previous note), or NaN for none.</param>
    /// <param name="lengthSamples">Samples until the note is released.</param>
    /// <param name="offsetCents">Extra detune, used to spread unison copies.</param>
    /// <param name="gain">Extra gain, used to keep unison from getting louder.</param>
    /// <param name="startPhase">Oscillator start position 0..1; unison copies start apart so they don't cancel.</param>
    public Voice(Instrument instrument, int pitch, double glideFromPitch, long lengthSamples, int sampleRate,
                 double offsetCents = 0, float gain = 1f, double startPhase = 0)
    {
        _instrument = instrument;
        _sampleRate = sampleRate;
        _secondsPerSample = 1.0 / sampleRate;
        _basePitch = pitch + (instrument.Detune + offsetCents) / 100.0;
        _glideFrom = instrument.Glide > 0 && !double.IsNaN(glideFromPitch) ? glideFromPitch - pitch : 0;
        _gain = (float)instrument.Volume * gain;
        _filtered = instrument.Filter.Mode != FilterMode.Off;
        _amp = new EnvelopeGenerator(instrument.Envelope, sampleRate);
        _filterEnvelope = new EnvelopeGenerator(instrument.Filter.Envelope, sampleRate);
        _samplesUntilRelease = Math.Max(1, lengthSamples);
        _phase = startPhase;
        for (int i = 0; i < _opPhase.Length; i++)
            _opPhase[i] = startPhase;
        UpdateControl();
    }

    public bool IsFinished => _amp.IsDone;

    /// <summary>Lets go of the note now (used for notes held on the computer keyboard, which have no fixed length).</summary>
    public void Release()
    {
        _samplesUntilRelease = 0;
        _amp.Release();
        _filterEnvelope.Release();
    }

    /// <summary>Adds this voice's output to <paramref name="destination"/>. Stops early once the note has faded out.</summary>
    public void Render(Span<float> destination)
    {
        for (int i = 0; i < destination.Length && !_amp.IsDone; i++)
            destination[i] += Next();
    }

    private float Next()
    {
        if (--_controlCountdown <= 0)
            UpdateControl();

        if (_samplesUntilRelease > 0 && --_samplesUntilRelease == 0)
        {
            _amp.Release();
            _filterEnvelope.Release();
        }

        float sample = _instrument.Type == InstrumentType.Fm ? NextFm() : NextChip();
        if (_filtered)
        {
            _filterEnvelope.Next();
            sample = _filter.Process(sample);
        }

        _time += _secondsPerSample;
        return sample * _amp.Next() * _gain;
    }

    /// <summary>Recalculates pitch, filter cutoff and FM operator levels.</summary>
    private void UpdateControl()
    {
        _controlCountdown = ControlInterval;
        double semitones = _basePitch;

        if (_glideFrom != 0)
            semitones += _glideFrom * Math.Max(0, 1 - _time / _instrument.Glide);

        var pitchEnvelope = _instrument.PitchEnvelope;
        if (pitchEnvelope.Amount != 0)
            semitones += pitchEnvelope.Amount * Math.Max(0, 1 - _time / Math.Max(0.001, pitchEnvelope.Decay));

        var vibrato = _instrument.Vibrato;
        if (vibrato.Depth > 0)
        {
            double fadeIn = Math.Clamp((_time - vibrato.Delay) / 0.15, 0, 1);
            semitones += vibrato.Depth / 100.0 * fadeIn * Math.Sin(2 * Math.PI * vibrato.Rate * _time);
        }

        double frequency = 440.0 * Math.Pow(2, (semitones - 69) / 12.0);
        if (_instrument.Type == InstrumentType.Chip && _instrument.Waveform is Waveform.Noise or Waveform.MetalNoise)
            frequency *= NoiseClockMultiplier;
        _dt = frequency / _sampleRate;

        if (_filtered)
        {
            var filter = _instrument.Filter;
            double cutoff = filter.Cutoff * Math.Pow(2, filter.EnvelopeAmount * _filterEnvelope.Level);
            _filter.Configure(filter.Mode, cutoff, filter.Resonance, _sampleRate);
        }

        if (_instrument.Type == InstrumentType.Fm)
        {
            for (int i = 0; i < FmSettings.OperatorCount; i++)
            {
                var op = _instrument.Fm.Operators[i];
                _opAmp[i] = op.Level * (op.Decay > 0 ? Math.Exp(-_time / op.Decay * 3) : 1);
            }
        }
    }

    private float NextChip()
    {
        switch (_instrument.Waveform)
        {
            case Waveform.Noise or Waveform.MetalNoise:
                _phase += _dt;
                while (_phase >= 1.0)
                {
                    _phase -= 1.0;
                    int bit = (_lfsr ^ (_lfsr >> 1)) & 1;
                    _lfsr = (ushort)((_lfsr >> 1) | (bit << 14));
                    // Metal noise also feeds bit 6, making a 127-step loop: short enough to hear as a pitch.
                    if (_instrument.Waveform == Waveform.MetalNoise)
                        _lfsr = (ushort)((_lfsr & ~0x40) | (bit << 6));
                    _noiseValue = (_lfsr & 1) == 0 ? 1f : -1f;
                }
                return _noiseValue;

            case Waveform.Custom:
            {
                var table = _instrument.CustomWave;
                double position = _phase * table.Length;
                int index = (int)position;
                float fraction = (float)(position - index);
                float a = table[index % table.Length], b = table[(index + 1) % table.Length];
                Advance();
                return a + (b - a) * fraction;
            }

            default:
            {
                float sample = Oscillator.Sample(_instrument.Waveform, _phase, _dt);
                Advance();
                return sample;
            }
        }
    }

    private void Advance()
    {
        _phase += _dt;
        if (_phase >= 1.0)
            _phase -= Math.Floor(_phase);
    }

    private float NextFm()
    {
        var fm = _instrument.Fm;
        var ops = fm.Operators;

        // Operator 4 can modulate itself: average of its last two outputs avoids a harsh oscillation.
        double feedback = fm.Feedback * 0.5 * (_feedback1 + _feedback2);
        double output;

        switch (fm.Algorithm)
        {
            case FmAlgorithm.Serial:
            {
                double o4 = Op(3, feedback), o3 = Op(2, o4), o2 = Op(1, o3);
                output = Op(0, o2);
                Remember(o4);
                break;
            }
            case FmAlgorithm.Branch:
            {
                double o4 = Op(3, feedback), o3 = Op(2, 0), o2 = Op(1, o3);
                output = Op(0, o2 + o4);
                Remember(o4);
                break;
            }
            case FmAlgorithm.TwoPairs:
            {
                double o2 = Op(1, 0), o4 = Op(3, feedback);
                output = (Op(0, o2) + Op(2, o4)) * 0.7;
                Remember(o4);
                break;
            }
            case FmAlgorithm.ThreeToOne:
            {
                double o2 = Op(1, 0), o3 = Op(2, 0), o4 = Op(3, feedback);
                output = Op(0, o2 + o3 + o4);
                Remember(o4);
                break;
            }
            case FmAlgorithm.OneToThree:
            {
                double o4 = Op(3, feedback);
                output = (Op(0, o4) + Op(1, o4) + Op(2, o4)) * 0.58;
                Remember(o4);
                break;
            }
            default: // Additive
            {
                double o4 = Op(3, feedback);
                output = (Op(0, 0) + Op(1, 0) + Op(2, 0) + o4) * 0.5;
                Remember(o4);
                break;
            }
        }

        for (int i = 0; i < FmSettings.OperatorCount; i++)
        {
            _opPhase[i] += _dt * ops[i].Ratio;
            if (_opPhase[i] >= 1.0)
                _opPhase[i] -= Math.Floor(_opPhase[i]);
        }
        return (float)output;

        // One operator: a sine wave whose phase is pushed around by the modulation input.
        double Op(int index, double modulation) =>
            Math.Sin(2 * Math.PI * (_opPhase[index] + modulation * FmIndex)) * _opAmp[index];

        void Remember(double o4)
        {
            _feedback2 = _feedback1;
            _feedback1 = _opAmp[3] > 0 ? o4 / _opAmp[3] : 0; // feedback depth comes from Feedback, not the level
        }
    }
}
