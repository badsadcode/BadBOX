using System.Buffers.Binary;
using Avalonia.Headless.XUnit;
using BadBox.App.Services;
using BadBox.App.ViewModels;
using BadBox.App.Views;
using BadBox.Audio;

namespace BadBox.App.Tests;

public class ExportFlowTests
{
    private static int SampleRateOf(byte[] wav) => BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24));
    private static int BitsOf(byte[] wav) => BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34));

    [AvaloniaFact]
    public async Task Exporting_the_mix_uses_the_chosen_format_and_rate()
    {
        var dialogs = new FakeDialogs { ExportAnswer = new ExportOptions(WavFormat.Pcm24, 48000, ExportKind.Song) };
        var h = new Harness(dialogs);

        await h.ViewModel.ExportWavCommand.ExecuteAsync(null);

        var wav = dialogs.LastWritten!.ToArray();
        Assert.Equal(48000, SampleRateOf(wav));
        Assert.Equal(24, BitsOf(wav));
        Assert.Contains("Exported", h.ViewModel.StatusText);
    }

    [AvaloniaFact]
    public async Task Exporting_stems_writes_one_numbered_file_per_audible_channel()
    {
        var folder = new MemoryFolder();
        var dialogs = new FakeDialogs { ExportAnswer = new ExportOptions(WavFormat.Float32, 44100, ExportKind.Stems), ExportFolder = folder };
        var h = new Harness(dialogs);
        h.ViewModel.Channels[1].Muted = true;     // Harmony is skipped
        h.ViewModel.Channels[0].Name = "Lead: main?";

        await h.ViewModel.ExportWavCommand.ExecuteAsync(null);

        Assert.Equal(["01 Lead_ main_.wav", "03 Bass.wav", "04 Hats.wav", "05 Kick.wav", "06 Snare.wav"], folder.Files.Keys.Order());
        Assert.All(folder.Files.Values, wav => Assert.Equal(32, BitsOf(wav)));
        Assert.Single(folder.Files.Values.Select(w => w.Length).Distinct()); // all the same length
        Assert.Contains("5 stems", h.ViewModel.StatusText);
    }

    [AvaloniaFact]
    public async Task Cancelling_the_options_exports_nothing()
    {
        var dialogs = new FakeDialogs { ExportAnswer = null };
        var h = new Harness(dialogs);

        await h.ViewModel.ExportWavCommand.ExecuteAsync(null);

        Assert.Null(dialogs.LastWritten);
    }

    [Theory]
    [InlineData("Lead", "Lead")]
    [InlineData("A/B: test?", "A_B_ test_")]
    [InlineData("Ends with dots...", "Ends with dots")]
    [InlineData("  ", "Untitled")]
    [InlineData("tab\there", "tab_here")]
    public void File_names_are_safe_on_windows(string name, string expected) =>
        Assert.Equal(expected, MainViewModel.SafeFileName(name));

    [AvaloniaFact]
    public async Task Exporting_midi_writes_a_readable_file_with_one_track_per_channel()
    {
        var dialogs = new FakeDialogs { ExportAnswer = new ExportOptions(WavFormat.Pcm16, 44100, ExportKind.Midi) };
        var h = new Harness(dialogs);

        await h.ViewModel.ExportWavCommand.ExecuteAsync(null);

        var back = new MemoryStream(dialogs.LastWritten!.ToArray()); // the export closed it; ToArray still works
        var import = BadBox.Midi.MidiFiles.Import(back, "x");
        Assert.Equal(h.ViewModel.Song.Channels.Count, import.Song.Channels.Count);
    }

    [AvaloniaFact]
    public void Export_dialog_shows_the_last_choice_and_returns_what_is_picked()
    {
        var dialog = new ExportDialog(new ExportOptions(WavFormat.Pcm24, 96000, ExportKind.Stems));

        Assert.Equal(new ExportOptions(WavFormat.Pcm24, 96000, ExportKind.Stems), dialog.Chosen);
    }
}

public class ImportMidiTests
{
    /// <summary>Dialogs that hand over a MIDI file when asked to open one.</summary>
    private sealed class MidiOpeningDialogs(byte[] midi) : IFileDialogs
    {
        private readonly FakeDialogs _rest = new();
        public Task<Stream?> OpenReadAsync(FileKind kind, string? startFolder = null) =>
            Task.FromResult<Stream?>(kind == FileKind.Midi ? new MemoryStream(midi) : null);
        public Task<Stream?> OpenWriteAsync(FileKind kind, string suggestedName, string? startFolder = null) => _rest.OpenWriteAsync(kind, suggestedName, startFolder);
        public Task<ISongFile?> PickSongToOpenAsync() => _rest.PickSongToOpenAsync();
        public Task<ISongFile?> PickSongToSaveAsync(string suggestedName) => _rest.PickSongToSaveAsync(suggestedName);
        public Task<ISongFile?> SongFileFromPathAsync(string path) => _rest.SongFileFromPathAsync(path);
        public Task<bool?> AskAsync(string title, string message, string yes, string no) => _rest.AskAsync(title, message, yes, no);
        public Task<ExportOptions?> AskExportOptionsAsync(ExportOptions current) => _rest.AskExportOptionsAsync(current);
        public Task<IExportFolder?> PickExportFolderAsync() => _rest.PickExportFolderAsync();
        public Task<SaveChoice> AskToSaveChangesAsync(string songName) => _rest.AskToSaveChangesAsync(songName);
        public Task<bool> ShowHumToNotesAsync(BadBox.App.ViewModels.HumViewModel hum) => _rest.ShowHumToNotesAsync(hum);
    }

    [AvaloniaFact]
    public async Task Importing_midi_replaces_the_song_as_unsaved_work_and_is_undoable()
    {
        using var midi = new MemoryStream();
        BadBox.Midi.MidiFiles.Export(BadBox.Core.DemoSong.Create(), midi);
        var h = new Harness(new MidiOpeningDialogs(midi.ToArray()));
        var before = h.ViewModel.Song;

        await h.ViewModel.ImportMidiCommand.ExecuteAsync(null);

        Assert.NotSame(before, h.ViewModel.Song);
        Assert.Equal(6, h.ViewModel.Song.Channels.Count);
        Assert.True(h.ViewModel.HasUnsavedChanges);
        Assert.Null(h.ViewModel.CurrentFile); // Save will ask where
        Assert.Contains("Imported 6 parts", h.ViewModel.StatusText);

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Same(before, h.ViewModel.Song);
    }
}
