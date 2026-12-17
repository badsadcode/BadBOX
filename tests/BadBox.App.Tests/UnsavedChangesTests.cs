using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using BadBox.App.Services;
using BadBox.App.Views;
using BadBox.Core;

namespace BadBox.App.Tests;

/// <summary>Answers questions and file pickers the way a test tells it to, and records what happened.</summary>
public sealed class FakeDialogs : IFileDialogs
{
    public SaveChoice Answer { get; set; } = SaveChoice.Cancel;
    public bool CancelFilePicker { get; set; }
    public int TimesAsked { get; private set; }
    public MemoryStream? Saved { get; private set; }

    public Task<SaveChoice> AskToSaveChangesAsync(string songName)
    {
        TimesAsked++;
        return Task.FromResult(Answer);
    }

    public Task<Stream?> OpenWriteAsync(FileKind kind, string suggestedName, string? startFolder = null)
    {
        if (CancelFilePicker)
            return Task.FromResult<Stream?>(null);
        Saved = new MemoryStream();
        return Task.FromResult<Stream?>(Saved);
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
    public Task<Stream?> OpenReadAsync(FileKind kind, string? startFolder = null) => Real.OpenReadAsync(kind, startFolder);
    public Task<Stream?> OpenWriteAsync(FileKind kind, string suggestedName, string? startFolder = null) =>
        Real.OpenWriteAsync(kind, suggestedName, startFolder);
}
