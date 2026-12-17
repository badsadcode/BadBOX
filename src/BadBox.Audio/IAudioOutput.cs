namespace BadBox.Audio;

/// <summary>
/// A real-time audio device. The synth engine knows nothing about devices; an output just pulls
/// samples from an <see cref="ISampleSource"/> on its own thread and sends them to the speakers.
/// </summary>
public interface IAudioOutput : IDisposable
{
    /// <summary>Human-readable description, shown in the status bar.</summary>
    string Name { get; }

    int SampleRate { get; }
    bool IsPlaying { get; }

    /// <summary>
    /// Roughly how long between a sample being produced and being heard. Recording subtracts it, so notes
    /// land where the player heard the beat, not where the engine was.
    /// </summary>
    double LatencySeconds => 0;

    void Start(ISampleSource source);
    void Stop();
}

/// <summary>Used when no audio device is available. Playback "runs" but nothing is heard.</summary>
public sealed class NullAudioOutput(string reason) : IAudioOutput
{
    public string Name { get; } = reason;
    public int SampleRate => 44100;
    public bool IsPlaying { get; private set; }

    public void Start(ISampleSource source) => IsPlaying = true;
    public void Stop() => IsPlaying = false;
    public void Dispose() { }
}
