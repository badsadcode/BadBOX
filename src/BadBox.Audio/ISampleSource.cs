namespace BadBox.Audio;

/// <summary>Anything that produces audio: mono float samples in the range -1..1.</summary>
public interface ISampleSource
{
    int SampleRate { get; }

    /// <summary>Fills the whole buffer. Called from the audio thread, so it must not block or allocate much.</summary>
    void Read(Span<float> buffer);
}
