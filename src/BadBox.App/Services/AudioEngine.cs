using BadBox.Audio;
using BadBox.Core;

namespace BadBox.App.Services;

/// <summary>
/// Connects the UI to the speakers. The output is started on first use and then keeps running with a
/// <see cref="LiveMixer"/>, so note previews can be heard whether or not the song is playing.
/// </summary>
/// <remarks>
/// The audio thread never touches <see cref="Song"/> directly: <see cref="Play"/> and <see cref="Sync"/>
/// hand it a frozen <see cref="SongSnapshot"/>. Call <see cref="Sync"/> after every edit.
/// </remarks>
public sealed class AudioEngine(IAudioOutput output) : IDisposable
{
    private readonly LiveMixer _mixer = new(output.SampleRate);

    public string OutputName => output.Name;
    public bool HasDevice => output is not NullAudioOutput;
    public bool IsPlaying => _mixer.Sequencer is not null;

    /// <summary>Song tick being heard, or -1 when stopped.</summary>
    public int CurrentTick => _mixer.Sequencer?.CurrentTick ?? -1;

    /// <summary>Ticks per bar of the song as the audio thread currently has it.</summary>
    public int TicksPerBar => _mixer.Sequencer?.TicksPerBar ?? 1;

    /// <summary>
    /// Starts the song, optionally after a count-in. <paramref name="loop"/> true: repeat the loop region from its
    /// first bar. False: play the whole song once from bar 1 (<see cref="HasReachedEnd"/> turns true at the end).
    /// </summary>
    public void Play(Song song, int countInBars = 0, bool loop = true)
    {
        _mixer.MasterVolume = (float)song.MasterVolume;
        _mixer.Sequencer = new Sequencer(SongSnapshot.From(song), output.SampleRate, loop, countInBars) { Metronome = _metronome };
        EnsureRunning();
    }

    private bool _metronome;

    /// <summary>Clicks on every beat while playing.</summary>
    public bool Metronome
    {
        get => _metronome;
        set
        {
            _metronome = value;
            if (_mixer.Sequencer is { } sequencer)
                sequencer.Metronome = value;
        }
    }

    /// <summary>True while the count-in is clicking, before the song itself starts.</summary>
    public bool IsCountingIn => _mixer.Sequencer?.IsCountingIn ?? false;

    /// <summary>Song ticks played since Play (not counting the count-in).</summary>
    public long TicksPlayed => _mixer.Sequencer?.TicksPlayed ?? 0;

    public void Stop() => _mixer.Sequencer = null;

    /// <summary>A song played without looping has passed its last tick (its last notes may still be ringing).</summary>
    public bool HasReachedEnd => _mixer.Sequencer?.HasReachedEnd ?? false;

    /// <summary>Hands the latest version of the song to the audio thread. Cheap; call after every edit.</summary>
    public void Sync(Song song)
    {
        _mixer.MasterVolume = (float)song.MasterVolume;
        _mixer.Sequencer?.Update(SongSnapshot.From(song));
    }

    /// <summary>Plays one note through a channel's instrument, volume and pan (even if muted: it's an audition).</summary>
    public void Preview(Channel channel, int pitch, double seconds, double velocity = 1)
    {
        // A private copy: the audio thread reads it while the UI may keep editing the original.
        _mixer.Preview(channel.Instrument.Clone(), pitch, seconds, (float)(channel.Volume * velocity), (float)channel.Pan);
        EnsureRunning();
    }

    /// <summary>Starts a note held until <see cref="ReleaseNote"/> (computer keyboard or MIDI keyboard).</summary>
    public void HoldNote(int key, Channel channel, int pitch, double velocity = 1)
    {
        _mixer.HoldNote(key, channel.Instrument.Clone(), pitch, (float)(channel.Volume * velocity), (float)channel.Pan);
        EnsureRunning();
    }

    /// <summary>How far behind the audio thread the speakers are (see <see cref="IAudioOutput.LatencySeconds"/>).</summary>
    public double LatencySeconds => output.LatencySeconds;

    public void ReleaseNote(int key) => _mixer.ReleaseNote(key);

    private void EnsureRunning()
    {
        if (!output.IsPlaying)
            output.Start(_mixer);
    }

    public void Dispose()
    {
        output.Stop();
        output.Dispose();
    }
}
