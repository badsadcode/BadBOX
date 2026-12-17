using BadBox.Core;

namespace BadBox.Audio;

/// <summary>
/// Plays a <see cref="Song"/>: walks through it step by step, starts voices for notes, and mixes them.
/// </summary>
/// <remarks>
/// Runs on the audio thread. It only reads the song, and reads tempo and patterns fresh at every step,
/// so edits made in the UI while playing are heard at the next step.
/// </remarks>
public sealed class Sequencer : ISampleSource
{
    private const int MaxVoices = 64;

    /// <summary>Overall gain before the soft clipper, so four loud channels don't distort.</summary>
    private const float MasterGain = 0.35f;

    private readonly Song _song;
    private readonly List<Voice> _voices = new(MaxVoices);
    private double _samplesUntilNextStep;
    private int _nextStep;
    private volatile int _currentStep = -1;

    public Sequencer(Song song, int sampleRate)
    {
        _song = song;
        SampleRate = sampleRate;
    }

    public int SampleRate { get; }

    /// <summary>When false, playback stops triggering notes after the last bar (used for WAV export).</summary>
    public bool Loop { get; set; } = true;

    /// <summary>The step currently playing, counted from the start of the song. -1 before the first step.</summary>
    public int CurrentStep => _currentStep;

    /// <summary>True once a non-looping song has passed its end and every note has faded out.</summary>
    public bool IsFinished => !Loop && _nextStep >= _song.TotalSteps && _voices.Count == 0;

    public void Read(Span<float> buffer)
    {
        for (int i = 0; i < buffer.Length; i++)
        {
            if (_samplesUntilNextStep <= 0)
            {
                TriggerStep();
                _samplesUntilNextStep += _song.SecondsPerStep * SampleRate;
            }
            _samplesUntilNextStep--;

            float mix = 0f;
            for (int v = _voices.Count - 1; v >= 0; v--)
            {
                var voice = _voices[v];
                mix += voice.Next();
                if (voice.IsFinished)
                    _voices.RemoveAt(v);
            }

            // tanh soft-clips: quiet signals pass unchanged, loud peaks are rounded off instead of cracking.
            buffer[i] = MathF.Tanh(mix * MasterGain);
        }
    }

    private void TriggerStep()
    {
        if (_nextStep >= _song.TotalSteps)
        {
            if (!Loop)
                return;
            _nextStep = 0;
        }

        int step = _nextStep++;
        _currentStep = step;

        int bar = step / _song.StepsPerBar;
        int stepInBar = step % _song.StepsPerBar;
        long samplesPerStep = (long)(_song.SecondsPerStep * SampleRate);

        foreach (var channel in _song.Channels)
        {
            if (channel.Muted || channel.PatternAt(bar) is not { } pattern)
                continue;

            foreach (var note in pattern.Notes)
            {
                if (note.Start != stepInBar || _voices.Count >= MaxVoices)
                    continue;
                // Snapshot the instrument at note start; edits apply from the next note on.
                _voices.Add(new Voice(channel, channel.Instrument, note.Pitch, note.Length * samplesPerStep, SampleRate));
            }
        }
    }
}
