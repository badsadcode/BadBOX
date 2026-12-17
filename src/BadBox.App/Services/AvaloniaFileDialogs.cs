using Avalonia.Controls;
using Avalonia.Platform.Storage;
using BadBox.Core;

namespace BadBox.App.Services;

public sealed class AvaloniaFileDialogs(TopLevel owner) : IFileDialogs
{
    private static readonly FilePickerFileType SongType = new("BadBox song") { Patterns = ["*" + SongSerializer.FileExtension] };
    private static readonly FilePickerFileType WavType = new("WAV audio") { Patterns = ["*.wav"] };
    private static readonly FilePickerFileType MidiType = new("MIDI file") { Patterns = ["*.mid", "*.midi"] };
    private static readonly FilePickerFileType InstrumentType = new("BadBox instrument") { Patterns = ["*" + PresetStore.FileExtension] };

    public async Task<Stream?> OpenReadAsync(FileKind kind, string? startFolder = null)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = kind switch
            {
                FileKind.Instrument => "Load instrument", FileKind.Midi => "Import MIDI file", FileKind.Wav => "Load a recording", _ => "Open song",
            },
            AllowMultiple = false,
            FileTypeFilter = [TypeFor(kind)],
            SuggestedStartLocation = await FolderAsync(startFolder),
        });
        return files.Count > 0 ? await files[0].OpenReadAsync() : null;
    }

    public async Task<Stream?> OpenWriteAsync(FileKind kind, string suggestedName, string? startFolder = null)
    {
        var type = TypeFor(kind);
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = kind switch
            {
                FileKind.Wav => "Export WAV", FileKind.Midi => "Export MIDI", FileKind.Instrument => "Save preset", _ => "Save song",
            },
            SuggestedStartLocation = await FolderAsync(startFolder),
            SuggestedFileName = suggestedName,
            DefaultExtension = type.Patterns![0].TrimStart('*'),
            FileTypeChoices = [type],
        });
        return file is null ? null : await file.OpenWriteAsync();
    }

    public async Task<ISongFile?> PickSongToOpenAsync()
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open song",
            AllowMultiple = false,
            FileTypeFilter = [SongType],
        });
        return files.Count > 0 ? new StorageSongFile(files[0]) : null;
    }

    public async Task<ISongFile?> PickSongToSaveAsync(string suggestedName)
    {
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save song as",
            SuggestedFileName = suggestedName,
            DefaultExtension = SongSerializer.FileExtension,
            FileTypeChoices = [SongType],
        });
        return file is null ? null : new StorageSongFile(file);
    }

    public async Task<ISongFile?> SongFileFromPathAsync(string path)
    {
        if (!File.Exists(path))
            return null;
        var file = await owner.StorageProvider.TryGetFileFromPathAsync(path);
        return file is null ? null : new StorageSongFile(file);
    }

    public async Task<bool?> AskAsync(string title, string message, string yes, string no)
    {
        if (owner is not Window window)
            return null;
        return await new Views.QuestionDialog(title, message, yes, no).ShowDialog<bool?>(window);
    }

    public async Task<bool> ShowHumToNotesAsync(ViewModels.HumViewModel hum)
    {
        if (owner is not Window window)
            return false;
        return await new Views.HumWindow { DataContext = hum }.ShowDialog<bool?>(window) == true;
    }

    public async Task<ExportOptions?> AskExportOptionsAsync(ExportOptions current)
    {
        if (owner is not Window window)
            return null;
        return await new Views.ExportDialog(current).ShowDialog<ExportOptions?>(window);
    }

    public async Task<IExportFolder?> PickExportFolderAsync()
    {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Export stems into folder",
            AllowMultiple = false,
        });
        return folders.Count > 0 ? new StorageExportFolder(folders[0]) : null;
    }

    private sealed class StorageExportFolder(IStorageFolder folder) : IExportFolder
    {
        public string Name => folder.Name;

        public async Task<Stream> CreateFileAsync(string fileName)
        {
            var file = await folder.CreateFileAsync(fileName) ?? throw new IOException($"Could not create {fileName}");
            return await file.OpenWriteAsync();
        }
    }

    private sealed class StorageSongFile(IStorageFile file) : ISongFile
    {
        public string Name => file.Name;
        public string? LocalPath => file.TryGetLocalPath();
        public Task<Stream> OpenReadAsync() => file.OpenReadAsync();
        public Task<Stream> OpenWriteAsync() => file.OpenWriteAsync();
    }

    public async Task<SaveChoice> AskToSaveChangesAsync(string songName)
    {
        if (owner is not Window window)
            return SaveChoice.Cancel;
        var dialog = new Views.SaveChangesDialog(songName);
        return await dialog.ShowDialog<SaveChoice?>(window) ?? SaveChoice.Cancel; // closed with X = cancel
    }

    private static FilePickerFileType TypeFor(FileKind kind) => kind switch
    {
        FileKind.Wav => WavType,
        FileKind.Instrument => InstrumentType,
        FileKind.Midi => MidiType,
        _ => SongType,
    };

    private async Task<IStorageFolder?> FolderAsync(string? path) =>
        path is null ? null : await owner.StorageProvider.TryGetFolderFromPathAsync(path);
}
