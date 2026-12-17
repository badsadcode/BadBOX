using System.Collections.Concurrent;
using BadBox.Core;

namespace BadBox.Audio;

/// <summary>
/// What the speakers actually hear: the song (if playing) plus any notes being auditioned, through the master bus.
/// It runs all the time once started, producing silence when there is nothing to play.
/// </summary>
/// <remarks>
/// Threading: the UI thread calls <see cref="Preview"/> and sets <see cref="Sequencer"/> and <see cref="MasterVolume"/>;
/// the audio thread calls <see cref="Read"/>. Previews go through a lock-free queue and the sequencer is swapped as
/// a whole reference, so the audio thread never waits on the UI.
/// </remarks>
public sealed class LiveMixer(int sampleRate) : ISampleSource
{
    private const int MaxPreviewVoices = 16;

    private sealed record PreviewVoice(Voice Voice, float Left, float Right);

    private readonly ConcurrentQueue<PreviewVoice> _incoming = new();
    private readonly List<PreviewVoice> _previews = new(MaxPreviewVoices);
    private readonly MasterBus _master = new(sampleRate);
    private volatile Sequencer? _sequencer;
    private volatile float _masterVolume = 0.8f;

    public int SampleRate { get; } = sampleRate;

    /// <summary>The song being played, or null for none. Swapping it cuts the old song's notes off.</summary>
    public Sequencer? Sequencer
    {
        get => _sequencer;
        set => _sequencer = value;
    }

    public float MasterVolume
    {
        get => _masterVolume;
        set => _masterVolume = value;
    }

    /// <summary>Plays a single note through a channel's instrument, volume and pan, e.g. when a note is drawn.</summary>
    public void Preview(InstrumentSettings instrument, int pitch, double seconds, float volume = 0.8f, float pan = 0f)
    {
        long lengthSamples = (long)(Math.Max(0.02, seconds) * SampleRate);
        var (left, right) = Panning.Gains(pan, volume);
        _incoming.Enqueue(new PreviewVoice(new Voice(instrument, pitch, lengthSamples, SampleRate), left, right));
    }

    public void Read(Span<float> stereo)
    {
        if (_sequencer is { } sequencer)
            sequencer.Read(stereo);
        else
            stereo.Clear();

        while (_incoming.TryDequeue(out var preview))
        {
            if (_previews.Count >= MaxPreviewVoices)
                _previews.RemoveAt(0); // oldest preview makes room
            _previews.Add(preview);
        }

        if (_previews.Count > 0)
        {
            for (int i = 0; i + 1 < stereo.Length; i += 2)
            {
                for (int v = _previews.Count - 1; v >= 0; v--)
                {
                    var preview = _previews[v];
                    float sample = preview.Voice.Next();
                    stereo[i] += sample * preview.Left;
                    stereo[i + 1] += sample * preview.Right;
                    if (preview.Voice.IsFinished)
                        _previews.RemoveAt(v);
                }
            }
        }

        _master.Process(stereo, _masterVolume);
    }
}
