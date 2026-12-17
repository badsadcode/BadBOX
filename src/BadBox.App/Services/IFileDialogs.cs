namespace BadBox.App.Services;

public enum FileKind { Song, Wav, Instrument }

/// <summary>
/// A song file the user picked. Kept after Open and Save as, so Save (Ctrl+S) can write to it again
/// without asking. Hides the platform's file type so view models stay testable.
/// </summary>
public interface ISongFile
{
    /// <summary>File name for messages, e.g. "First Light.badbox".</summary>
    string Name { get; }

    Task<Stream> OpenReadAsync();

    /// <summary>Opens for writing. Callers empty it first (the platform may not truncate an existing file).</summary>
    Task<Stream> OpenWriteAsync();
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

    /// <summary>Asks whether to save the changes to a song before it's closed or replaced.</summary>
    Task<SaveChoice> AskToSaveChangesAsync(string songName);
}
