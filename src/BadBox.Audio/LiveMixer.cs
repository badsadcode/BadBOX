using System.Collections.Concurrent;
using BadBox.Core;

namespace BadBox.Audio;

/// <summary>
/// What the speakers actually hear: the song (if playing) plus any notes being auditioned.
/// It runs all the time once started, producing silence when there is nothing to play.
/// </summary>
/// <remarks>
/// Threading: the UI thread calls <see cref="Preview"/> and sets <see cref="Sequencer"/>; the audio thread
/// calls <see cref="Read"/>. Previews go through a lock-free queue and the sequencer is swapped as a whole
/// reference, so the audio thread never waits on the UI.
/// </remarks>
public sealed class LiveMixer(int sampleRate) : ISampleSource
{
    private const int MaxPreviewVoices = 16;

    private readonly ConcurrentQueue<Voice> _incoming = new();
    private readonly List<Voice> _previews = new(MaxPreviewVoices);
    private volatile Sequencer? _sequencer;

    public int SampleRate { get; } = sampleRate;

    /// <summary>The song being played, or null for none. Swapping it cuts the old song's notes off.</summary>
    public Sequencer? Sequencer
    {
        get => _sequencer;
        set => _sequencer = value;
    }

    /// <summary>Plays a single note with the given instrument, e.g. when a note is drawn.</summary>
    public void Preview(Instrument instrument, int pitch, double seconds)
    {
        // The voice copies what it needs from the instrument now, so later edits don't affect it.
        long lengthSamples = (long)(Math.Max(0.02, seconds) * SampleRate);
        _incoming.Enqueue(new Voice(instrument, pitch, lengthSamples, SampleRate));
    }

    public void Read(Span<float> buffer)
    {
        if (_sequencer is { } sequencer)
            sequencer.Read(buffer);
        else
            buffer.Clear();

        while (_incoming.TryDequeue(out var voice))
        {
            if (_previews.Count >= MaxPreviewVoices)
                _previews.RemoveAt(0); // oldest preview makes room
            _previews.Add(voice);
        }
        if (_previews.Count == 0)
            return;

        for (int i = 0; i < buffer.Length; i++)
        {
            float mix = 0f;
            for (int v = _previews.Count - 1; v >= 0; v--)
            {
                mix += _previews[v].Next();
                if (_previews[v].IsFinished)
                    _previews.RemoveAt(v);
            }
            buffer[i] = Math.Clamp(buffer[i] + Mixing.Master(mix), -1f, 1f);
        }
    }
}
