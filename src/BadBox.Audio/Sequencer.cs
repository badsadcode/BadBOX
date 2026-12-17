using BadBox.Core;

namespace BadBox.Audio;

/// <summary>
/// Plays a song: walks through it tick by tick, starts voices for notes, and mixes each channel
/// into stereo with its volume and pan. Output is the channel mix only; <see cref="MasterBus"/> comes after.
/// </summary>
/// <remarks>
/// Runs on the audio thread and only ever reads immutable <see cref="SongSnapshot"/>s. The UI hands over a
/// new snapshot with <see cref="Update"/> after every edit; it takes effect at the start of the next block.
/// Channels are matched by <see cref="ChannelSnapshot.Id"/>, so notes keep ringing when channels move around.
/// </remarks>
public sealed class Sequencer : ISampleSource
{
    private const int MaxVoicesPerChannel = 32;

    /// <summary>Volume/pan changes glide over ~5 ms instead of jumping, which would click.</summary>
    private const double SmoothingSeconds = 0.005;

    private sealed class ChannelState(int id)
    {
        public readonly int Id = id;
        public readonly List<Voice> Voices = new(MaxVoicesPerChannel);
        public float GainLeft, GainRight, TargetLeft, TargetRight;
    }

    private readonly float _smoothing;
    private SongSnapshot _song;
    private SongSnapshot? _pending; // written by the UI thread, taken by the audio thread (Interlocked)
    private ChannelState[] _channels = [];
    private long _tick;             // next tick to process, counted from the start of the song
    private double _samplesUntilTick;
    private volatile int _currentTick = -1;

    /// <param name="loop">True: repeat the song's loop region, starting at its first bar. False: play the whole song once (export).</param>
    public Sequencer(SongSnapshot song, int sampleRate, bool loop = true)
    {
        SampleRate = sampleRate;
        Loop = loop;
        _smoothing = (float)(1 - Math.Exp(-1.0 / (SmoothingSeconds * sampleRate)));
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

    /// <summary>True once a non-looping song has passed its end and every note has faded out.</summary>
    public bool IsFinished => !Loop && _tick >= _song.TotalTicks && _channels.All(c => c.Voices.Count == 0);

    /// <summary>Hands over an edited song. Safe to call from any thread; heard from the next block.</summary>
    public void Update(SongSnapshot song) => Interlocked.Exchange(ref _pending, song);

    public void Read(Span<float> stereo)
    {
        if (Interlocked.Exchange(ref _pending, null) is { } updated)
            Apply(updated, snapGains: false);

        double samplesPerTick = _song.SamplesPerTick(SampleRate);
        for (int i = 0; i + 1 < stereo.Length; i += 2)
        {
            if (_samplesUntilTick <= 0)
            {
                ProcessTick();
                _samplesUntilTick += samplesPerTick;
            }
            _samplesUntilTick--;

            float left = 0f, right = 0f;
            foreach (var channel in _channels)
            {
                channel.GainLeft += (channel.TargetLeft - channel.GainLeft) * _smoothing;
                channel.GainRight += (channel.TargetRight - channel.GainRight) * _smoothing;

                var voices = channel.Voices;
                if (voices.Count == 0)
                    continue;
                float mono = 0f;
                for (int v = voices.Count - 1; v >= 0; v--)
                {
                    mono += voices[v].Next();
                    if (voices[v].IsFinished)
                        voices.RemoveAt(v);
                }
                left += mono * channel.GainLeft;
                right += mono * channel.GainRight;
            }
            stereo[i] = left;
            stereo[i + 1] = right;
        }
    }

    /// <summary>Switches to a new snapshot, keeping the sounding voices of channels that still exist.</summary>
    private void Apply(SongSnapshot song, bool snapGains)
    {
        var old = _channels;
        var states = new ChannelState[song.Channels.Length];
        for (int i = 0; i < states.Length; i++)
        {
            var snapshot = song.Channels[i];
            var state = Array.Find(old, c => c.Id == snapshot.Id);
            bool isNew = state is null;
            state ??= new ChannelState(snapshot.Id);

            var (left, right) = Panning.Gains(snapshot.Pan, snapshot.Audible ? snapshot.Volume : 0f);
            state.TargetLeft = left;
            state.TargetRight = right;
            if (snapGains || isNew)
            {
                state.GainLeft = left;
                state.GainRight = right;
            }
            states[i] = state;
        }
        _channels = states;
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
            return; // finished; let ringing notes fade out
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
            var voices = _channels[c].Voices;
            foreach (var note in channel.NotesAt(bar))
            {
                // Notes past the end of the bar (e.g. after shortening the time signature) are kept but silent.
                if (note.Start != tickInBar || note.Start >= ticksPerBar)
                    continue;
                if (voices.Count >= MaxVoicesPerChannel)
                    voices.RemoveAt(0); // steal the oldest voice
                voices.Add(new Voice(channel.Instrument, note.Pitch, (long)(note.Length * samplesPerTick), SampleRate));
            }
        }
    }
}
