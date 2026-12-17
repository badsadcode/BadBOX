using BadBox.Core;

namespace BadBox.Audio;

/// <summary>Runs an ADSR <see cref="Envelope"/> one sample at a time. Linear segments, simple and predictable.</summary>
public struct EnvelopeGenerator
{
    private enum Stage { Attack, Decay, Sustain, Release, Done }

    // Very short times cause clicks, so every segment lasts at least this long.
    private const double MinSeconds = 0.001;

    private readonly double _attackStep;
    private readonly double _decayStep;
    private readonly double _sustain;
    private readonly double _releaseSeconds;
    private readonly int _sampleRate;
    private double _releaseStep;
    private Stage _stage;
    private double _level;

    public EnvelopeGenerator(Envelope settings, int sampleRate)
    {
        _sampleRate = sampleRate;
        _sustain = Math.Clamp(settings.Sustain, 0, 1);
        _attackStep = 1.0 / (Math.Max(settings.Attack, MinSeconds) * sampleRate);
        _decayStep = (1.0 - _sustain) / (Math.Max(settings.Decay, MinSeconds) * sampleRate);
        _releaseSeconds = Math.Max(settings.Release, MinSeconds);
        _stage = Stage.Attack;
        _level = 0;
    }

    public readonly bool IsDone => _stage == Stage.Done;

    /// <summary>Current level, 0 to 1, without advancing.</summary>
    public readonly float Level => (float)_level;

    /// <summary>The note was let go: fade out from wherever the level is now.</summary>
    public void Release()
    {
        if (_stage is Stage.Release or Stage.Done)
            return;
        _stage = Stage.Release;
        _releaseStep = _level / (_releaseSeconds * _sampleRate);
    }

    public float Next()
    {
        switch (_stage)
        {
            case Stage.Attack:
                _level += _attackStep;
                if (_level >= 1.0)
                {
                    _level = 1.0;
                    _stage = Stage.Decay;
                }
                break;
            case Stage.Decay:
                _level -= _decayStep;
                if (_level <= _sustain)
                {
                    _level = _sustain;
                    _stage = Stage.Sustain;
                }
                break;
            case Stage.Release:
                _level -= _releaseStep;
                if (_level <= 0)
                {
                    _level = 0;
                    _stage = Stage.Done;
                }
                break;
        }

        // A sustain level of 0 means the note is silent once the decay finishes, so free the voice early.
        if (_stage == Stage.Sustain && _sustain <= 0)
            _stage = Stage.Done;

        return (float)_level;
    }
}
