using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using BadBox.App.Services;
using BadBox.App.Views;
using BadBox.Core;

namespace BadBox.App.Tests;

/// <summary>A song file in memory. Like real files, writing doesn't truncate by itself.</summary>
public sealed class MemorySongFile(string name, byte[]? content = null, string? localPath = null) : ISongFile
{
    private byte[] _content = content ?? [];
    public string Name { get; } = name;
    public string? LocalPath { get; } = localPath;
    public int Writes { get; private set; }
    public string Text => System.Text.Encoding.UTF8.GetString(_content);

    public Task<Stream> OpenReadAsync() => Task.FromResult<Stream>(new MemoryStream(_content));

    public Task<Stream> OpenWriteAsync()
    {
        Writes++;
        var stream = new CommitOnDispose(this);
        stream.Write(_content); // start with the old content, as an un-truncated file would
        stream.Position = 0;
        return Task.FromResult<Stream>(stream);
    }

    private sealed class CommitOnDispose(MemorySongFile file) : MemoryStream
    {
        protected override void Dispose(bool disposing)
        {
            file._content = ToArray();
            base.Dispose(disposing);
        }
    }
}

/// <summary>Answers questions and file pickers the way a test tells it to, and records what happened.</summary>
public sealed class FakeDialogs : IFileDialogs
{
    public SaveChoice Answer { get; set; } = SaveChoice.Cancel;
    public bool CancelFilePicker { get; set; }
    public int TimesAsked { get; private set; }
    public int SavePickerShown { get; private set; }
    public MemorySongFile? FileToOpen { get; set; }
    public bool? QuestionAnswer { get; set; }
    public List<string> Questions { get; } = [];
    public Dictionary<string, MemorySongFile> FilesByPath { get; } = [];

    public Task<ISongFile?> SongFileFromPathAsync(string path) =>
        Task.FromResult<ISongFile?>(FilesByPath.TryGetValue(path, out var file) ? file : null);

    public ExportOptions? ExportAnswer { get; set; }
    public MemoryFolder? ExportFolder { get; set; }
    public MemoryStream? LastWritten { get; private set; }

    public Task<ExportOptions?> AskExportOptionsAsync(ExportOptions current) => Task.FromResult(ExportAnswer);

    /// <summary>What the Hum window does in a test: given the window's view model, return "insert?".</summary>
    public Func<BadBox.App.ViewModels.HumViewModel, Task<bool>>? HumWindow { get; set; }
    public Task<bool> ShowHumToNotesAsync(BadBox.App.ViewModels.HumViewModel hum) => HumWindow?.Invoke(hum) ?? Task.FromResult(false);
    public Task<IExportFolder?> PickExportFolderAsync() => Task.FromResult<IExportFolder?>(ExportFolder);

    public Task<bool?> AskAsync(string title, string message, string yes, string no)
    {
        Questions.Add(message);
        return Task.FromResult(QuestionAnswer);
    }
    public MemorySongFile? LastSaveTarget { get; private set; }
    public MemoryStream? Saved => LastSaveTarget is { } f ? new MemoryStream(System.Text.Encoding.UTF8.GetBytes(f.Text)) : null;

    public Task<ISongFile?> PickSongToOpenAsync() => Task.FromResult<ISongFile?>(FileToOpen);

    public Task<ISongFile?> PickSongToSaveAsync(string suggestedName)
    {
        SavePickerShown++;
        if (CancelFilePicker)
            return Task.FromResult<ISongFile?>(null);
        LastSaveTarget = new MemorySongFile(suggestedName);
        return Task.FromResult<ISongFile?>(LastSaveTarget);
    }

    public Task<SaveChoice> AskToSaveChangesAsync(string songName)
    {
        TimesAsked++;
        return Task.FromResult(Answer);
    }

    public Task<Stream?> OpenWriteAsync(FileKind kind, string suggestedName, string? startFolder = null)
    {
        if (CancelFilePicker)
            return Task.FromResult<Stream?>(null);
        LastWritten = new MemoryStream();
        return Task.FromResult<Stream?>(LastWritten);
    }

    public Task<Stream?> OpenReadAsync(FileKind kind, string? startFolder = null) => Task.FromResult<Stream?>(null);
}

public class UnsavedChangesTests
{
    [AvaloniaFact]
    public void A_fresh_start_has_nothing_unsaved()
    {
        var h = new Harness();
        Assert.False(h.ViewModel.HasUnsavedChanges);
        Assert.Equal("First Light — BadBox", h.ViewModel.WindowTitle);
    }

    [AvaloniaFact]
    public void Edits_count_and_undoing_back_to_the_saved_state_does_not()
    {
        var h = new Harness();
        h.ViewModel.AddNote(new Note(90, 0, 24));
        Assert.True(h.ViewModel.HasUnsavedChanges);
        Assert.Equal("First Light • — BadBox", h.ViewModel.WindowTitle);

        h.ViewModel.UndoCommand.Execute(null);
        Assert.False(h.ViewModel.HasUnsavedChanges);
    }

    [AvaloniaFact]
    public void Changes_outside_undo_count_too()
    {
        var h = new Harness();
        h.ViewModel.Channels[0].Muted = true;
        Assert.True(h.ViewModel.HasUnsavedChanges);

        var h2 = new Harness();
        h2.ViewModel.SongName = "Renamed";
        Assert.True(h2.ViewModel.HasUnsavedChanges);
    }

    [AvaloniaFact]
    public async Task Saving_clears_the_mark_and_writes_the_song()
    {
        var dialogs = new FakeDialogs();
        var h = new Harness(dialogs);
        h.ViewModel.AddNote(new Note(90, 0, 24));

        Assert.True(await h.ViewModel.SaveSongAsync());

        Assert.False(h.ViewModel.HasUnsavedChanges);
        var saved = SongSerializer.FromJson(System.Text.Encoding.UTF8.GetString(dialogs.Saved!.ToArray()));
        Assert.Contains(new Note(90, 0, 24), saved.Channels[0].PatternAt(0)!.Notes);
    }

    [AvaloniaFact]
    public async Task Cancelling_the_file_picker_is_not_a_save()
    {
        var h = new Harness(new FakeDialogs { CancelFilePicker = true });
        h.ViewModel.AddNote(new Note(90, 0, 24));

        Assert.False(await h.ViewModel.SaveSongAsync());
        Assert.True(h.ViewModel.HasUnsavedChanges);
    }

    [AvaloniaTheory]
    [InlineData(SaveChoice.DontSave, false, true)]
    [InlineData(SaveChoice.Cancel, false, false)]
    [InlineData(SaveChoice.Save, false, true)]
    [InlineData(SaveChoice.Save, true, false)] // chose Save, then cancelled the file picker: stay
    public async Task Answers_decide_whether_to_go_ahead(SaveChoice answer, bool cancelPicker, bool goesAhead)
    {
        var h = new Harness(new FakeDialogs { Answer = answer, CancelFilePicker = cancelPicker });
        h.ViewModel.AddNote(new Note(90, 0, 24));

        Assert.Equal(goesAhead, await h.ViewModel.ConfirmDiscardChangesAsync());
    }

    [AvaloniaFact]
    public void New_asks_first_only_when_there_is_something_to_lose()
    {
        var dialogs = new FakeDialogs { Answer = SaveChoice.Cancel };
        var h = new Harness(dialogs);
        var demo = h.ViewModel.Song;

        h.ViewModel.NewEmptySongCommand.Execute(null); // nothing changed yet: no question
        Assert.Equal(0, dialogs.TimesAsked);
        Assert.NotSame(demo, h.ViewModel.Song);

        h.ViewModel.SelectCell(h.Cell(0, 0));
        h.ViewModel.AddNote(new Note(60, 0, 24));
        var edited = h.ViewModel.Song;
        h.ViewModel.NewEmptySongCommand.Execute(null); // now asked; Cancel keeps the song
        Assert.Equal(1, dialogs.TimesAsked);
        Assert.Same(edited, h.ViewModel.Song);
    }

    [AvaloniaFact]
    public void Closing_with_unsaved_changes_asks_and_dont_save_closes()
    {
        var h = new Harness(new AvaloniaFileDialogsForTest());
        h.ViewModel.AddNote(new Note(90, 0, 24));
        bool closed = false;
        h.Window.Closed += (_, _) => closed = true;

        h.Window.Close();
        h.Pump();
        Assert.False(closed);
        var dialog = h.Window.OwnedWindows.OfType<SaveChangesDialog>().Single();

        dialog.FindControl<Button>("DontSaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        h.Pump();

        Assert.True(closed);
    }

    [AvaloniaFact]
    public void Closing_and_cancelling_keeps_the_window_open()
    {
        var h = new Harness(new AvaloniaFileDialogsForTest());
        h.ViewModel.AddNote(new Note(90, 0, 24));
        bool closed = false;
        h.Window.Closed += (_, _) => closed = true;

        h.Window.Close();
        h.Pump();
        var dialog = h.Window.OwnedWindows.OfType<SaveChangesDialog>().Single();
        dialog.FindControl<Button>("CancelButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        h.Pump();

        Assert.False(closed);
        Assert.True(h.ViewModel.HasUnsavedChanges);
    }

    [AvaloniaFact]
    public void Closing_without_changes_does_not_ask()
    {
        var h = new Harness(new AvaloniaFileDialogsForTest());
        bool closed = false;
        h.Window.Closed += (_, _) => closed = true;

        h.Window.Close();
        h.Pump();

        Assert.True(closed);
        Assert.Empty(h.Window.OwnedWindows);
    }
}

/// <summary>The real dialogs, but owned by the harness window, which is only known after the harness creates it.</summary>
public sealed class AvaloniaFileDialogsForTest : IFileDialogs
{
    private static IFileDialogs Real => new AvaloniaFileDialogs(TopLevelFinder.Last!);

    public Task<SaveChoice> AskToSaveChangesAsync(string songName) => Real.AskToSaveChangesAsync(songName);
    public Task<ISongFile?> PickSongToOpenAsync() => Real.PickSongToOpenAsync();
    public Task<ISongFile?> PickSongToSaveAsync(string suggestedName) => Real.PickSongToSaveAsync(suggestedName);
    public Task<ISongFile?> SongFileFromPathAsync(string path) => Real.SongFileFromPathAsync(path);
    public Task<bool?> AskAsync(string title, string message, string yes, string no) => Real.AskAsync(title, message, yes, no);
    public Task<ExportOptions?> AskExportOptionsAsync(ExportOptions current) => Real.AskExportOptionsAsync(current);
    public Task<IExportFolder?> PickExportFolderAsync() => Real.PickExportFolderAsync();
    public Task<bool> ShowHumToNotesAsync(BadBox.App.ViewModels.HumViewModel hum) => Real.ShowHumToNotesAsync(hum);
    public Task<Stream?> OpenReadAsync(FileKind kind, string? startFolder = null) => Real.OpenReadAsync(kind, startFolder);
    public Task<Stream?> OpenWriteAsync(FileKind kind, string suggestedName, string? startFolder = null) =>
        Real.OpenWriteAsync(kind, suggestedName, startFolder);
}

public class SaveAndSaveAsTests
{
    [AvaloniaFact]
    public async Task First_save_asks_where_then_ctrl_s_just_saves()
    {
        var dialogs = new FakeDialogs();
        var h = new Harness(dialogs);
        h.ViewModel.AddNote(new Note(90, 0, 24));

        Assert.True(await h.ViewModel.SaveSongAsync());
        Assert.Equal(1, dialogs.SavePickerShown);
        var file = dialogs.LastSaveTarget!;

        h.ViewModel.AddNote(new Note(91, 24, 24));
        Assert.True(await h.ViewModel.SaveSongAsync());

        Assert.Equal(1, dialogs.SavePickerShown);      // not asked again
        Assert.Equal(2, file.Writes);
        Assert.Contains(new Note(91, 24, 24), SongSerializer.FromJson(file.Text).Channels[0].PatternAt(0)!.Notes);
        Assert.False(h.ViewModel.HasUnsavedChanges);
    }

    [AvaloniaFact]
    public async Task Saving_a_smaller_song_over_a_bigger_file_leaves_no_leftovers()
    {
        var dialogs = new FakeDialogs();
        var h = new Harness(dialogs);
        await h.ViewModel.SaveSongAsync();
        var file = dialogs.LastSaveTarget!;

        h.ViewModel.SelectCell(h.Cell(0, 0));
        h.ViewModel.Roll.SelectAll();
        h.ViewModel.Roll.DeleteSelection();   // the file gets much shorter
        await h.ViewModel.SaveSongAsync();

        var reloaded = SongSerializer.FromJson(file.Text); // would throw on trailing garbage
        Assert.Empty(reloaded.Channels[0].PatternAt(0)!.Notes);
    }

    [AvaloniaFact]
    public async Task Save_as_switches_to_the_new_file()
    {
        var dialogs = new FakeDialogs();
        var h = new Harness(dialogs);
        await h.ViewModel.SaveSongAsync();
        var first = dialogs.LastSaveTarget!;

        await h.ViewModel.SaveSongAsAsync();
        var second = dialogs.LastSaveTarget!;
        h.ViewModel.AddNote(new Note(90, 0, 24));
        await h.ViewModel.SaveSongAsync();

        Assert.NotSame(first, second);
        Assert.Equal(1, first.Writes);
        Assert.Equal(2, second.Writes);
        Assert.Same(second, h.ViewModel.CurrentFile);
    }

    [AvaloniaFact]
    public async Task An_opened_song_saves_back_to_its_file()
    {
        var file = new MemorySongFile("Old.badbox", System.Text.Encoding.UTF8.GetBytes(SongSerializer.ToJson(DemoSong.Create())));
        var dialogs = new FakeDialogs { FileToOpen = file };
        var h = new Harness(dialogs);

        h.ViewModel.OpenSongCommand.Execute(null);
        h.ViewModel.SongName = "Changed";
        await h.ViewModel.SaveSongAsync();

        Assert.Equal(0, dialogs.SavePickerShown);
        Assert.Equal("Changed", SongSerializer.FromJson(file.Text).Name);
    }

    [AvaloniaFact]
    public async Task The_file_follows_the_song_through_undo_of_new()
    {
        var dialogs = new FakeDialogs();
        var h = new Harness(dialogs);
        await h.ViewModel.SaveSongAsync();
        var demoFile = h.ViewModel.CurrentFile;

        h.ViewModel.NewEmptySongCommand.Execute(null);
        Assert.Null(h.ViewModel.CurrentFile);          // a new song has no file: Save will ask

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Same(demoFile, h.ViewModel.CurrentFile); // the demo's file came back with it
    }

    [AvaloniaFact]
    public void Ctrl_shift_s_is_save_as()
    {
        var dialogs = new FakeDialogs { CancelFilePicker = true };
        var h = new Harness(dialogs);

        h.Window.KeyPress(Avalonia.Input.Key.S, Avalonia.Input.RawInputModifiers.Control | Avalonia.Input.RawInputModifiers.Shift,
            Avalonia.Input.PhysicalKey.S, null);
        h.Pump();

        Assert.Equal(1, dialogs.SavePickerShown);
    }
}


/// <summary>An export folder in memory: file name → bytes.</summary>
public sealed class MemoryFolder : IExportFolder
{
    public string Name => "Stems";
    public Dictionary<string, byte[]> Files { get; } = [];

    public Task<Stream> CreateFileAsync(string fileName) => Task.FromResult<Stream>(new Capture(this, fileName));

    private sealed class Capture(MemoryFolder folder, string name) : MemoryStream
    {
        protected override void Dispose(bool disposing)
        {
            folder.Files[name] = ToArray();
            base.Dispose(disposing);
        }
    }
}
