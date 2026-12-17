using Avalonia.Controls;
using Avalonia.Platform.Storage;
using BadBox.Core;

namespace BadBox.App.Services;

public sealed class AvaloniaFileDialogs(TopLevel owner) : IFileDialogs
{
    private static readonly FilePickerFileType SongType = new("BadBox song") { Patterns = ["*" + SongSerializer.FileExtension] };
    private static readonly FilePickerFileType WavType = new("WAV audio") { Patterns = ["*.wav"] };

    public async Task<Stream?> OpenReadAsync(FileKind kind)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open song",
            AllowMultiple = false,
            FileTypeFilter = [TypeFor(kind)],
        });
        return files.Count > 0 ? await files[0].OpenReadAsync() : null;
    }

    public async Task<Stream?> OpenWriteAsync(FileKind kind, string suggestedName)
    {
        var type = TypeFor(kind);
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = kind == FileKind.Wav ? "Export WAV" : "Save song",
            SuggestedFileName = suggestedName,
            DefaultExtension = type.Patterns![0].TrimStart('*'),
            FileTypeChoices = [type],
        });
        return file is null ? null : await file.OpenWriteAsync();
    }

    private static FilePickerFileType TypeFor(FileKind kind) => kind == FileKind.Wav ? WavType : SongType;
}
