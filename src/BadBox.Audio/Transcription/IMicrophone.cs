namespace BadBox.Audio.Transcription;

/// <summary>A microphone to record humming from. Behind an interface so the app can be tested with a fake one.</summary>
public interface IMicrophone : IDisposable
{
    /// <summary>Starts a new recording. False with a reason if there's no microphone or it can't be opened.</summary>
    bool Start(out string error);

    /// <summary>Ends the recording and returns it.</summary>
    MonoAudio Stop();

    bool IsRecording { get; }

    /// <summary>Loudest recent sample, 0..1, for a level meter (safe to read from the UI thread).</summary>
    float Level { get; }

    /// <summary>Length of the recording so far.</summary>
    double Seconds { get; }
}
