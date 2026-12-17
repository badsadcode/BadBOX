using BadBox.Audio;
using BadBox.Core;

namespace BadBox.App.Services;

/// <summary>
/// Connects the UI to the speakers. The output is started on first use and then keeps running with a
/// <see cref="LiveMixer"/>, so note previews can be heard whether or not the song is playing.
/// </summary>
public sealed class AudioEngine(IAudioOutput output) : IDisposable
{
    private readonly LiveMixer _mixer = new(output.SampleRate);

    public string OutputName => output.Name;
    public bool HasDevice => output is not NullAudioOutput;
    public bool IsPlaying => _mixer.Sequencer is not null;

    /// <summary>Song position of the step being heard, or -1 when stopped.</summary>
    public int CurrentStep => _mixer.Sequencer?.CurrentStep ?? -1;

    public void Play(Song song)
    {
        _mixer.Sequencer = new Sequencer(song, output.SampleRate);
        EnsureRunning();
    }

    public void Stop() => _mixer.Sequencer = null;

    /// <summary>Plays one note with a channel's instrument (muted or not: it's an audition).</summary>
    public void Preview(Instrument instrument, int pitch, double seconds)
    {
        _mixer.Preview(instrument, pitch, seconds);
        EnsureRunning();
    }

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
