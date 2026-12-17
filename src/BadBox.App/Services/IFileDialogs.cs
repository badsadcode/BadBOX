namespace BadBox.App.Services;

public enum FileKind { Song, Wav, Instrument }

/// <summary>The answer to "save changes before closing?".</summary>
public enum SaveChoice { Save, DontSave, Cancel }

/// <summary>File pickers and questions, behind an interface so view models don't touch windows directly.</summary>
public interface IFileDialogs
{
    /// <summary>Asks for a file to open. Null if the user cancelled.</summary>
    Task<Stream?> OpenReadAsync(FileKind kind, string? startFolder = null);

    /// <summary>Asks where to save. Null if the user cancelled.</summary>
    Task<Stream?> OpenWriteAsync(FileKind kind, string suggestedName, string? startFolder = null);

    /// <summary>Asks whether to save the changes to a song before it's closed or replaced.</summary>
    Task<SaveChoice> AskToSaveChangesAsync(string songName);
}
