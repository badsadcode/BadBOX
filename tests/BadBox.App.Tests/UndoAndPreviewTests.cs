using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using BadBox.App.ViewModels;
using BadBox.Core;

namespace BadBox.App.Tests;

public class UndoAndPreviewTests
{
    [AvaloniaFact]
    public void Drawing_into_an_empty_bar_then_undo_restores_the_empty_bar()
    {
        var h = new Harness();
        var harmonyBar1 = h.Cell(1, 0); // Harmony is silent in bar 1 of the demo song
        h.ViewModel.SelectCell(harmonyBar1);
        Assert.Equal(0, harmonyBar1.PatternNumber);

        h.ViewModel.AddNote(new Note(60, 0, 2));
        Assert.NotEqual(0, harmonyBar1.PatternNumber);
        Assert.Single(h.ViewModel.SelectedNotes);

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Equal(0, harmonyBar1.PatternNumber);
        Assert.Empty(h.ViewModel.SelectedNotes);

        h.ViewModel.RedoCommand.Execute(null);
        Assert.NotEqual(0, harmonyBar1.PatternNumber);
        Assert.Single(h.ViewModel.SelectedNotes);
    }

    [AvaloniaFact]
    public void Click_and_drag_a_note_is_one_undo_step()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(1, 0));

        h.Window.MouseDown(h.RollPoint(64, 2 * 24), MouseButton.Left);
        h.Window.MouseMove(h.RollPoint(64, 4 * 24));
        h.Window.MouseMove(h.RollPoint(64, 6 * 24));
        h.Window.MouseUp(h.RollPoint(64, 6 * 24), MouseButton.Left);
        h.Pump();

        // Snapped to the 1/16 grid: starts at sixteenth 2, ends after sixteenth 6.
        Assert.Equal([new Note(64, 2 * 24, 5 * 24)], h.ViewModel.SelectedNotes.ToArray());

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Empty(h.ViewModel.SelectedNotes);
        Assert.False(h.ViewModel.History.CanUndo);
    }

    [AvaloniaFact]
    public void Clicking_a_note_deletes_it_and_undo_brings_it_back()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(0, 0)); // Lead bar 1 starts with A4 (69) at step 0
        int before = h.ViewModel.SelectedNotes.Length;

        h.Window.MouseDown(h.RollPoint(69, 0), MouseButton.Left);
        h.Window.MouseUp(h.RollPoint(69, 0), MouseButton.Left);
        h.Pump();
        Assert.Equal(before - 1, h.ViewModel.SelectedNotes.Length);

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Equal(before, h.ViewModel.SelectedNotes.Length);
    }

    [AvaloniaFact]
    public void Ctrl_Z_and_Ctrl_Y_work_from_the_keyboard()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(1, 0));
        h.ViewModel.AddNote(new Note(60, 0, 1));

        h.Window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
        h.Pump();
        Assert.Empty(h.ViewModel.SelectedNotes);

        h.Window.KeyPress(Key.Y, RawInputModifiers.Control, PhysicalKey.Y, "y");
        h.Pump();
        Assert.Single(h.ViewModel.SelectedNotes);
    }

    [AvaloniaFact]
    public void Undo_jumps_back_to_the_bar_that_was_edited()
    {
        var h = new Harness();
        var edited = h.Cell(2, 3);
        h.ViewModel.SelectCell(edited);
        h.ViewModel.AddNote(new Note(40, 15 * 24, 24));
        h.ViewModel.SelectCell(h.Cell(0, 6));

        h.ViewModel.UndoCommand.Execute(null);

        Assert.Same(edited, h.ViewModel.SelectedCell);
    }

    [AvaloniaFact]
    public void Waveform_change_can_be_undone()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(0, 0));
        h.ViewModel.Editor!.Wave = ChannelEditorViewModel.WaveOptions.First(o => o.Value == Waveform.Saw);

        h.ViewModel.UndoCommand.Execute(null);

        Assert.Equal(Waveform.Square, h.ViewModel.Editor!.Wave.Value);
        Assert.Equal(Waveform.Square, h.ViewModel.Song.Channels[0].Instrument.Waveform);
    }

    [AvaloniaFact]
    public void Rapid_tempo_changes_undo_in_one_go()
    {
        var h = new Harness();
        decimal? original = h.ViewModel.Tempo;
        h.ViewModel.Tempo = original + 1;
        h.ViewModel.Tempo = original + 2;
        h.ViewModel.Tempo = original + 3;

        h.ViewModel.UndoCommand.Execute(null);

        Assert.Equal(original, h.ViewModel.Tempo);
        Assert.False(h.ViewModel.History.CanUndo);
    }

    [AvaloniaFact]
    public void Scrolling_a_cell_quickly_is_one_undo_step()
    {
        var h = new Harness();
        var cell = h.Cell(0, 0);
        int original = cell.PatternNumber;
        h.ViewModel.ChangePattern(cell, +1);
        h.ViewModel.ChangePattern(cell, +1);

        h.ViewModel.UndoCommand.Execute(null);

        Assert.Equal(original, cell.PatternNumber);
    }

    [AvaloniaFact]
    public void Adding_a_note_is_heard_even_when_the_song_is_stopped()
    {
        var h = new Harness();
        Assert.False(h.ViewModel.IsPlaying);
        Assert.Equal(0f, h.Output.PullPeak());

        h.ViewModel.SelectCell(h.Cell(2, 0)); // the bass: fast attack, no effects
        h.ViewModel.AddNote(new Note(60, 0, 24));

        Assert.True(h.Output.PullPeak() > 0.05f);
    }

    [AvaloniaFact]
    public void Clicking_the_keyboard_column_plays_that_pitch_without_editing()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(0, 0));
        var notesBefore = h.ViewModel.SelectedNotes;
        var keyColumn = h.Roll.TranslatePoint(new Point(10, Controls.PianoRoll.RowTop(72) + 5), h.Window)!.Value;

        h.Window.MouseDown(keyColumn, MouseButton.Left);
        h.Window.MouseUp(keyColumn, MouseButton.Left);
        h.Pump();

        Assert.True(h.Output.PullPeak() > 0.05f);
        Assert.Equal(notesBefore, h.ViewModel.SelectedNotes);
        Assert.False(h.ViewModel.History.CanUndo);
    }

    [AvaloniaFact]
    public void Undo_and_redo_buttons_are_disabled_with_nothing_to_do()
    {
        var h = new Harness();
        Assert.False(h.ViewModel.UndoCommand.CanExecute(null));
        Assert.False(h.ViewModel.RedoCommand.CanExecute(null));
        Assert.Equal("Nothing to undo", h.ViewModel.UndoTip);

        h.ViewModel.AddNote(new Note(60, 0, 1));
        Assert.True(h.ViewModel.UndoCommand.CanExecute(null));
        Assert.Equal("Undo add note (Ctrl+Z)", h.ViewModel.UndoTip);
    }

    [AvaloniaFact]
    public void Typing_a_space_in_the_song_name_does_not_start_playback()
    {
        var h = new Harness();
        var nameBox = h.Window.GetVisualDescendantsOfType<TextBox>().First(t => t.Classes.Contains("songName"));
        nameBox.Focus();
        h.Pump();

        h.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        h.Window.KeyTextInput(" ");
        h.Window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        h.Pump();

        Assert.False(h.ViewModel.IsPlaying);
    }
}

public class TransportKeyTests
{
    [AvaloniaFact]
    public void Space_toggles_playback_even_when_a_sequence_cell_has_focus()
    {
        var h = new Harness();
        var cellButton = h.Window.GetVisualDescendantsOfType<Button>().First(b => b.Classes.Contains("cell"));
        cellButton.Focus();
        h.Pump();

        h.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        h.Pump();
        Assert.True(h.ViewModel.IsPlaying);

        h.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        h.Pump();
        Assert.False(h.ViewModel.IsPlaying);
    }
}

internal static class VisualExtensions
{
    public static IEnumerable<T> GetVisualDescendantsOfType<T>(this Avalonia.Visual root) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<T>();
}
