using System.Collections.Concurrent;
using BadBox.Core;

namespace BadBox.Audio;

/// <summary>
/// What the speakers actually hear: the song (if playing) plus any notes being auditioned, through the master bus.
/// It runs all the time once started, producing silence when there is nothing to play.
/// </summary>
/// <remarks>
/// Previews go through their own <see cref="ChannelProcessor"/>, so they're heard with the instrument's
/// effects (a reverb pad previews with its reverb).
/// Threading: the UI thread calls <see cref="Preview"/> and sets <see cref="Sequencer"/> and <see cref="MasterVolume"/>;
/// the audio thread calls <see cref="Read"/>. Previews go through a lock-free queue and the sequencer is swapped as
/// a whole reference, so the audio thread never waits on the UI.
/// </remarks>
public sealed class LiveMixer(int sampleRate) : ISampleSource
{
    private sealed record PreviewNote(Instrument Instrument, int Pitch, long LengthSamples, float Volume, float Pan);

    private readonly ConcurrentQueue<PreviewNote> _incoming = new();
    private readonly ChannelProcessor _preview = new(id: -1, sampleRate);
    private readonly MasterBus _master = new(sampleRate);
    private Instrument _previewInstrument = new();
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

    /// <summary>Plays a single note through an instrument, volume and pan, e.g. when a note is drawn.</summary>
    /// <param name="instrument">A frozen copy: it will be read on the audio thread.</param>
    public void Preview(Instrument instrument, int pitch, double seconds, float volume = 0.8f, float pan = 0f)
    {
        long lengthSamples = (long)(Math.Max(0.02, seconds) * SampleRate);
        _incoming.Enqueue(new PreviewNote(instrument, pitch, lengthSamples, volume, pan));
    }

    public void Read(Span<float> stereo)
    {
        if (_sequencer is { } sequencer)
            sequencer.Read(stereo);
        else
            stereo.Clear();

        int frames = stereo.Length / 2;
        _preview.BeginBlock(frames);
        while (_incoming.TryDequeue(out var note))
        {
            _previewInstrument = note.Instrument;
            _preview.SetMix(note.Pan, note.Volume, snap: true);
            _preview.NoteOn(note.Instrument, note.Pitch, note.LengthSamples);
        }
        _preview.RenderVoices(0, frames);
        _preview.FinishBlock(stereo, frames, _previewInstrument, tempo: 120);

        _master.Process(stereo, _masterVolume);
    }
}
