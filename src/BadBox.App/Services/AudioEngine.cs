using BadBox.Audio;
using BadBox.Core;

namespace BadBox.App.Services;

/// <summary>Connects the UI to the audio output: starts and stops playback of a song.</summary>
public sealed class AudioEngine(IAudioOutput output) : IDisposable
{
    private Sequencer? _sequencer;

    public string OutputName => output.Name;
    public bool HasDevice => output is not NullAudioOutput;
    public bool IsPlaying => output.IsPlaying;

    /// <summary>Song position of the step being heard, or -1 when stopped.</summary>
    public int CurrentStep => _sequencer?.CurrentStep ?? -1;

    public void Play(Song song)
    {
        Stop();
        _sequencer = new Sequencer(song, output.SampleRate);
        output.Start(_sequencer);
    }

    public void Stop()
    {
        output.Stop();
        _sequencer = null;
    }

    public void Dispose()
    {
        Stop();
        output.Dispose();
    }
}
