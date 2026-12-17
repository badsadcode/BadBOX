using BadBox.Core;

namespace BadBox.Audio;

/// <summary>
/// Plays a song: walks through it tick by tick, starts notes, and mixes each channel's processed stereo output.
/// Output is the channel mix only; <see cref="MasterBus"/> comes after.
/// </summary>
/// <remarks>
/// Runs on the audio thread and only ever reads immutable <see cref="SongSnapshot"/>s. The UI hands over a
/// new snapshot with <see cref="Update"/> after every edit; it takes effect at the start of the next block.
/// Channels are matched by <see cref="ChannelSnapshot.Id"/>, so notes and effect tails keep going when channels move.
/// Each block is rendered in pieces split at tick boundaries, so notes start on the right sample, then
/// every channel runs its effects over the whole block.
/// </remarks>
public sealed class Sequencer : ISampleSource
{
    private SongSnapshot _song;
    private SongSnapshot? _pending; // written by the UI thread, taken by the audio thread (Interlocked)
    private ChannelProcessor[] _channels = [];
    private long _tick;             // next tick to process, counted from the start of the song
    private double _samplesUntilTick;
    private volatile int _currentTick = -1;

    /// <param name="loop">True: repeat the song's loop region, starting at its first bar. False: play the whole song once (export).</param>
    public Sequencer(SongSnapshot song, int sampleRate, bool loop = true)
    {
        SampleRate = sampleRate;
        Loop = loop;
        _song = song;
        Apply(song, snapGains: true);
        _tick = loop ? (long)song.LoopStart * song.TicksPerBar : 0;
    }

    public int SampleRate { get; }
    public bool Loop { get; }

    /// <summary>The tick currently playing, counted from the start of the song. -1 before the first tick.</summary>
    public int CurrentTick => _currentTick;

    /// <summary>Ticks per bar of the song being played (it may differ from the UI's song for a moment after an edit).</summary>
    public int TicksPerBar => Volatile.Read(ref _song).TicksPerBar;

    /// <summary>True once a non-looping song has passed its end and every note and effect tail has died away.</summary>
    public bool IsFinished => !Loop && _tick >= _song.TotalTicks && _channels.All(c => c.IsIdle);

    /// <summary>Hands over an edited song. Safe to call from any thread; heard from the next block.</summary>
    public void Update(SongSnapshot song) => Interlocked.Exchange(ref _pending, song);

    public void Read(Span<float> stereo)
    {
        if (Interlocked.Exchange(ref _pending, null) is { } updated)
            Apply(updated, snapGains: false);

        int frames = stereo.Length / 2;
        stereo.Clear();
        foreach (var channel in _channels)
            channel.BeginBlock(frames);

        double samplesPerTick = _song.SamplesPerTick(SampleRate);
        int position = 0;
        while (position < frames)
        {
            if (_samplesUntilTick <= 0)
            {
                ProcessTick();
                _samplesUntilTick += samplesPerTick;
            }
            int run = Math.Min(frames - position, Math.Max(1, (int)Math.Ceiling(_samplesUntilTick)));
            foreach (var channel in _channels)
                channel.RenderVoices(position, run);
            _samplesUntilTick -= run;
            position += run;
        }

        for (int c = 0; c < _channels.Length; c++)
            _channels[c].FinishBlock(stereo, frames, _song.Channels[c].Instrument, _song.Tempo);
    }

    /// <summary>Switches to a new snapshot, keeping the voices and effect state of channels that still exist.</summary>
    private void Apply(SongSnapshot song, bool snapGains)
    {
        var old = _channels;
        var processors = new ChannelProcessor[song.Channels.Length];
        for (int i = 0; i < processors.Length; i++)
        {
            var snapshot = song.Channels[i];
            var processor = Array.Find(old, c => c.Id == snapshot.Id);
            bool isNew = processor is null;
            processor ??= new ChannelProcessor(snapshot.Id, SampleRate, seed: snapshot.Id);
            processor.SetMix(snapshot.Pan, snapshot.Audible ? snapshot.Volume : 0f, snapGains || isNew);
            processors[i] = processor;
        }
        _channels = processors;
        Volatile.Write(ref _song, song);
    }

    private void ProcessTick()
    {
        var song = _song;
        int ticksPerBar = song.TicksPerBar;

        if (Loop)
        {
            long loopEnd = (long)song.LoopEnd * ticksPerBar;
            if (_tick >= loopEnd || _tick >= song.TotalTicks)
                _tick = (long)song.LoopStart * ticksPerBar;
        }
        else if (_tick >= song.TotalTicks)
        {
            return; // finished; let ringing notes and effects fade out
        }

        int bar = (int)(_tick / ticksPerBar);
        int tickInBar = (int)(_tick % ticksPerBar);
        _currentTick = (int)_tick;
        _tick++;

        double samplesPerTick = song.SamplesPerTick(SampleRate);
        for (int c = 0; c < song.Channels.Length; c++)
        {
            var channel = song.Channels[c];
            if (!channel.Audible)
                continue;
            foreach (var note in channel.NotesAt(bar))
            {
                // Notes past the end of the bar (e.g. after shortening the time signature) are kept but silent.
                if (note.Start == tickInBar && note.Start < ticksPerBar)
                    _channels[c].NoteOn(channel.Instrument, note.Pitch, (long)(note.Length * samplesPerTick), note.Velocity);
            }
        }
    }
}
