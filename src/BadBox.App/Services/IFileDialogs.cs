namespace BadBox.App.Services;

public enum FileKind { Song, Wav, Instrument, Midi }

/// <summary>What Export writes.</summary>
public enum ExportKind
{
    /// <summary>The whole song mixed into one WAV.</summary>
    Song,
    /// <summary>One WAV per channel.</summary>
    Stems,
    /// <summary>A MIDI file: notes only, for other music software.</summary>
    Midi,
}

/// <summary>
/// A song file the user picked. Kept after Open and Save as, so Save (Ctrl+S) can write to it again
/// without asking. Hides the platform's file type so view models stay testable.
/// </summary>
public interface ISongFile
{
    /// <summary>File name for messages, e.g. "First Light.badbox".</summary>
    string Name { get; }

    /// <summary>Full path on disk, if the file has one (for recent files and crash recovery); otherwise null.</summary>
    string? LocalPath { get; }

    Task<Stream> OpenReadAsync();

    /// <summary>Opens for writing. Callers empty it first (the platform may not truncate an existing file).</summary>
    Task<Stream> OpenWriteAsync();
}

/// <summary>How to export: file format, sample rate, and one mixed file or one file per channel.</summary>
public sealed record ExportOptions(BadBox.Audio.WavFormat Format, int SampleRate, ExportKind Kind)
{
    public static ExportOptions Default { get; } = new(BadBox.Audio.WavFormat.Pcm16, 44100, ExportKind.Song);
}

/// <summary>A folder the user picked to export stems into.</summary>
public interface IExportFolder
{
    string Name { get; }

    /// <summary>Creates (or replaces) a file in the folder and opens it for writing.</summary>
    Task<Stream> CreateFileAsync(string fileName);
}

/// <summary>The answer to "save changes before closing?".</summary>
public enum SaveChoice { Save, DontSave, Cancel }

/// <summary>File pickers and questions, behind an interface so view models don't touch windows directly.</summary>
public interface IFileDialogs
{
    /// <summary>Asks for a file to open. Null if the user cancelled.</summary>
    Task<Stream?> OpenReadAsync(FileKind kind, string? startFolder = null);

    /// <summary>Asks where to save. Null if the user cancelled.</summary>
    Task<Stream?> OpenWriteAsync(FileKind kind, string suggestedName, string? startFolder = null);

    /// <summary>Asks which song to open. Null if the user cancelled.</summary>
    Task<ISongFile?> PickSongToOpenAsync();

    /// <summary>Asks where to save a song ("Save as"). Null if the user cancelled.</summary>
    Task<ISongFile?> PickSongToSaveAsync(string suggestedName);

    /// <summary>A song file by path (recent files, crash recovery). Null if it no longer exists or can't be reached.</summary>
    Task<ISongFile?> SongFileFromPathAsync(string path);

    /// <summary>A two-answer question: true for <paramref name="yes"/>, false for <paramref name="no"/>, null if closed with the X.</summary>
    Task<bool?> AskAsync(string title, string message, string yes, string no);

    /// <summary>Shows the export options. Null if cancelled.</summary>
    Task<ExportOptions?> AskExportOptionsAsync(ExportOptions current);

    /// <summary>Asks for a folder to export stems into. Null if cancelled.</summary>
    Task<IExportFolder?> PickExportFolderAsync();

    /// <summary>Shows the Hum to notes window. True if the user chose to insert the notes.</summary>
    Task<bool> ShowHumToNotesAsync(ViewModels.HumViewModel hum);

    /// <summary>Asks whether to save the changes to a song before it's closed or replaced.</summary>
    Task<SaveChoice> AskToSaveChangesAsync(string songName);
}
