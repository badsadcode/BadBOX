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
    private long _ticksPlayed;      // song ticks played so far (not counting the count-in)
    private long _countInLeft;      // ticks of count-in still to go before the song starts

    // The metronome is its own little channel: a short sine "tick", higher on the first beat of the bar.
    private readonly ChannelProcessor _click;
    private static readonly Instrument ClickSound = new()
    {
        Waveform = Waveform.Sine,
        Volume = 0.7,
        Envelope = new Envelope { Attack = 0.001, Decay = 0.035, Sustain = 0, Release = 0.01 },
    };
    private const int ClickPitch = 84;       // C6
    private const int AccentPitch = 96;      // C7, the first beat of a bar
    private volatile bool _metronome;

    /// <param name="loop">True: repeat the song's loop region, starting at its first bar. False: play the whole song once (export).</param>
    /// <param name="countInBars">Bars of metronome clicks before the song starts (for recording). 0 = start straight away.</param>
    public Sequencer(SongSnapshot song, int sampleRate, bool loop = true, int countInBars = 0)
    {
        SampleRate = sampleRate;
        Loop = loop;
        _song = song;
        Apply(song, snapGains: true);
        _tick = loop ? (long)song.LoopStart * song.TicksPerBar : 0;
        _countInLeft = (long)Math.Max(0, countInBars) * song.TicksPerBar;
        _click = new ChannelProcessor(id: -2, sampleRate);
        _click.SetMix(pan: 0, volume: 1, snap: true);
    }

    /// <summary>Clicks on every beat while playing. Can be switched any time, from any thread.</summary>
    public bool Metronome
    {
        get => _metronome;
        set => _metronome = value;
    }

    /// <summary>True while the count-in is still clicking (the song hasn't started yet).</summary>
    public bool IsCountingIn => Interlocked.Read(ref _countInLeft) > 0;

    /// <summary>Song ticks played since the start (excluding the count-in). Lets recording tell the first pass from later loops.</summary>
    public long TicksPlayed => Interlocked.Read(ref _ticksPlayed);

    public int SampleRate { get; }
    public bool Loop { get; }

    /// <summary>The tick currently playing, counted from the start of the song. -1 before the first tick.</summary>
    public int CurrentTick => _currentTick;

    /// <summary>Ticks per bar of the song being played (it may differ from the UI's song for a moment after an edit).</summary>
    public int TicksPerBar => Volatile.Read(ref _song).TicksPerBar;

    /// <summary>True once a non-looping song has passed its end and every note and effect tail has died away.</summary>
    public bool IsFinished => HasReachedEnd && _channels.All(c => c.IsIdle);

    /// <summary>Played once (no loop) and past the last tick; ringing notes and effects may still be fading out.</summary>
    public bool HasReachedEnd => !Loop && _countInLeft == 0 && Interlocked.Read(ref _tick) >= _song.TotalTicks;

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
        _click.BeginBlock(frames);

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
            _click.RenderVoices(position, run);
            _samplesUntilTick -= run;
            position += run;
        }

        for (int c = 0; c < _channels.Length; c++)
            _channels[c].FinishBlock(stereo, frames, _song.Channels[c].Instrument, _song.Tempo);
        _click.FinishBlock(stereo, frames, ClickSound, _song.Tempo);
    }

    private void Click(SongSnapshot song, bool accent) =>
        _click.NoteOn(ClickSound, accent ? AccentPitch : ClickPitch, (long)(0.03 * SampleRate), velocity: accent ? 1 : 0.6);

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

        if (_countInLeft > 0)
        {
            // Count-in: clicks only, counting down to the song. The playhead stays at -1 meanwhile.
            long elapsed = (long)ticksPerBar * (int)Math.Ceiling((double)_countInLeft / ticksPerBar) - _countInLeft;
            if (elapsed % Song.TicksPerBeat == 0)
                Click(song, accent: elapsed % ticksPerBar == 0);
            Interlocked.Decrement(ref _countInLeft);
            return;
        }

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
        Interlocked.Increment(ref _ticksPlayed);

        if (_metronome && tickInBar % Song.TicksPerBeat == 0)
            Click(song, accent: tickInBar == 0);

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
