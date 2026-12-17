namespace BadBox.Audio;

/// <summary>Anything that produces audio: interleaved stereo float samples (L, R, L, R…) in the range -1..1.</summary>
public interface ISampleSource
{
    int SampleRate { get; }

    /// <summary>
    /// Fills the whole buffer with interleaved stereo frames (its length is always even).
    /// Called from the audio thread, so it must not block or allocate much.
    /// </summary>
    void Read(Span<float> stereo);
}
