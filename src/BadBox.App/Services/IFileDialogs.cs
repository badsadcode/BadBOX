namespace BadBox.App.Services;

public enum FileKind { Song, Wav, Instrument }

/// <summary>File pickers, behind an interface so view models don't touch windows directly.</summary>
public interface IFileDialogs
{
    /// <summary>Asks for a file to open. Null if the user cancelled.</summary>
    Task<Stream?> OpenReadAsync(FileKind kind, string? startFolder = null);

    /// <summary>Asks where to save. Null if the user cancelled.</summary>
    Task<Stream?> OpenWriteAsync(FileKind kind, string suggestedName, string? startFolder = null);
}
