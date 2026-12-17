using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using BadBox.App.ViewModels;
using BadBox.Core;

namespace BadBox.App.Tests;

/// <summary>The piano roll's editing logic, driven through its controller (positions in view ticks).</summary>
public class PianoRollEditingTests
{
    private const int Sixteenth = 24;

    // Lead, bar 1 (pattern 1, shared with bar 3): A4 at 0, C5 at 48, E5 at 96, D5 at 144, C5 at 192 (long), A4 at 288, G4 at 336.
    private static (Harness H, PianoRollViewModel Roll) Lead()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(0, 0));
        return (h, h.ViewModel.Roll);
    }

    private static Note[] Bar(Harness h, int channel, int bar) =>
        h.ViewModel.Song.Channels[channel].PatternAt(bar)?.Notes.ToArray() ?? [];

    [AvaloniaFact]
    public void Clicking_a_note_selects_it_instead_of_deleting_it()
    {
        var (h, roll) = Lead();
        int count = Bar(h, 0, 0).Length;

        roll.PointerDown(5, 69);
        roll.PointerUp();

        Assert.Equal(count, Bar(h, 0, 0).Length);
        Assert.Equal(new Note(69, 0, 48), Assert.Single(roll.SelectedNotes).Note);
        Assert.False(h.ViewModel.History.CanUndo);
    }

    [AvaloniaFact]
    public void Shift_click_adds_and_removes_from_the_selection()
    {
        var (_, roll) = Lead();
        roll.PointerDown(5, 69); roll.PointerUp();
        roll.PointerDown(50, 72, shift: true); roll.PointerUp();
        Assert.Equal(2, roll.SelectionCount);

        roll.PointerDown(5, 69, shift: true); roll.PointerUp();
        Assert.Equal(72, Assert.Single(roll.SelectedNotes).Note.Pitch);
    }

    [AvaloniaFact]
    public void Dragging_moves_the_selection_snapped_to_the_grid_as_one_undo_step()
    {
        var (h, roll) = Lead();
        var original = Bar(h, 0, 0);
        roll.PointerDown(5, 69); roll.PointerUp();
        roll.PointerDown(50, 72, shift: true); roll.PointerUp();

        roll.PointerDown(5, 69);
        roll.PointerMove(20, 70);
        roll.PointerMove(5 + 2 * Sixteenth + 3, 71); // two sixteenths later, two semitones up
        roll.PointerUp();

        var moved = Bar(h, 0, 0);
        Assert.Contains(new Note(71, 48, 48), moved);  // was A4 at 0
        Assert.Contains(new Note(74, 96, 48), moved);  // was C5 at 48
        Assert.Equal(2, roll.SelectionCount);

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Equal(original.OrderBy(n => n.Start), Bar(h, 0, 0).OrderBy(n => n.Start));
        Assert.False(h.ViewModel.History.CanUndo);
    }

    [AvaloniaFact]
    public void Moving_a_note_past_the_bar_line_puts_it_in_the_next_bar()
    {
        var (h, roll) = Lead();
        h.ViewModel.SelectCell(h.Cell(1, 3)); // Harmony: bars 4 and 5 shown
        h.ViewModel.SelectedView = MainViewModel.ViewOptions.First(o => o.Value == 2);
        h.ViewModel.SelectCell(h.Cell(1, 3));
        Assert.Equal(3, roll.FirstBar);
        Assert.Equal(0, h.ViewModel.Song.Channels[1].Sequence[3]); // Harmony bar 4 is empty

        roll.PointerDown(8 * Sixteenth, 60);   // adds a note in bar 4 (creating a pattern)
        roll.PointerUp();
        roll.PointerDown(8 * Sixteenth + 2, 60);
        roll.PointerMove(8 * Sixteenth + 2 + roll.TicksPerBar, 60); // one bar later
        roll.PointerUp();

        Assert.Empty(Bar(h, 1, 3));
        Assert.Contains(new Note(60, 8 * Sixteenth, Sixteenth), Bar(h, 1, 4));

        h.ViewModel.UndoCommand.Execute(null); // undo move
        h.ViewModel.UndoCommand.Execute(null); // undo add
        Assert.Equal(0, h.ViewModel.Song.Channels[1].Sequence[3]);
    }

    [AvaloniaFact]
    public void Ctrl_drag_copies_and_leaves_the_original()
    {
        var (h, roll) = Lead();
        roll.PointerDown(5, 69, ctrl: true);
        roll.PointerMove(5, 81);
        roll.PointerUp();

        Assert.Contains(new Note(69, 0, 48), Bar(h, 0, 0));
        Assert.Contains(new Note(81, 0, 48), Bar(h, 0, 0));
        Assert.Equal(81, Assert.Single(roll.SelectedNotes).Note.Pitch);
    }

    [AvaloniaFact]
    public void Dragging_a_notes_end_resizes_every_selected_note_by_the_same_amount()
    {
        var (h, roll) = Lead();
        roll.PointerDown(5, 69); roll.PointerUp();
        roll.PointerDown(50, 72, shift: true); roll.PointerUp();

        roll.PointerDown(46, 69, edgeTicks: 6);       // the end of A4 (0..48)
        roll.PointerMove(3 * Sixteenth + 3, 69);       // ends after the 4th sixteenth
        roll.PointerUp();

        Assert.Contains(new Note(69, 0, 96), Bar(h, 0, 0));
        Assert.Contains(new Note(72, 48, 96), Bar(h, 0, 0));
    }

    [AvaloniaFact]
    public void Resizing_stops_at_the_end_of_the_bar()
    {
        var (h, roll) = Lead();
        roll.PointerDown(340, 67); roll.PointerUp();  // G4 at 336..384, the bar's last note

        roll.PointerDown(382, 67, edgeTicks: 6);
        roll.PointerMove(roll.ViewTicks - 1, 67);
        roll.PointerUp();

        Assert.Contains(new Note(67, 336, 48), Bar(h, 0, 0));
    }

    [AvaloniaFact]
    public void Shift_drag_on_empty_space_box_selects()
    {
        var (_, roll) = Lead();

        roll.PointerDown(40, 80, shift: true);
        roll.PointerMove(150, 71);
        roll.PointerUp();

        // Inside the box: C5 (48), E5 (96), D5 (144). A4 at 0 is left of it; 69 is below it.
        Assert.Equal([72, 74, 76], roll.SelectedNotes.Select(n => n.Note.Pitch).Order());
        Assert.Null(roll.Box);
    }

    [AvaloniaFact]
    public void Right_drag_erases_several_notes_in_one_undo_step()
    {
        var (h, roll) = Lead();
        int count = Bar(h, 0, 0).Length;

        roll.PointerDown(5, 69, rightButton: true);
        roll.PointerMove(50, 72);
        roll.PointerMove(100, 76);
        roll.PointerUp();

        Assert.Equal(count - 3, Bar(h, 0, 0).Length);
        h.ViewModel.UndoCommand.Execute(null);
        Assert.Equal(count, Bar(h, 0, 0).Length);
    }

    [AvaloniaFact]
    public void Transposing_quickly_is_one_undo_step()
    {
        var (h, roll) = Lead();
        roll.PointerDown(5, 69); roll.PointerUp();

        roll.Transpose(1);
        roll.Transpose(1);
        roll.Transpose(12);

        Assert.Contains(new Note(83, 0, 48), Bar(h, 0, 0));
        h.ViewModel.UndoCommand.Execute(null);
        Assert.Contains(new Note(69, 0, 48), Bar(h, 0, 0));
    }

    [AvaloniaFact]
    public void Nudge_moves_by_the_grid()
    {
        var (h, roll) = Lead();
        roll.PointerDown(5, 69); roll.PointerUp();

        roll.Nudge(1);

        Assert.Contains(new Note(69, Sixteenth, 48), Bar(h, 0, 0));
    }

    [AvaloniaFact]
    public void Copy_and_paste_at_the_cursor_even_into_another_channel()
    {
        var (h, roll) = Lead();
        roll.PointerDown(5, 69); roll.PointerUp();
        roll.PointerDown(50, 72, shift: true); roll.PointerUp();
        roll.Copy();

        h.ViewModel.SelectCell(h.Cell(1, 0)); // Harmony, empty bar
        roll.SetCursor(4 * Sixteenth);
        roll.Paste();

        Assert.Equal([new Note(69, 96, 48), new Note(72, 144, 48)], Bar(h, 1, 0).OrderBy(n => n.Start));
        Assert.Equal(2, roll.SelectionCount);
        Assert.Equal(192, roll.CursorTick); // ready to paste again right after
    }

    [AvaloniaFact]
    public void Duplicate_repeats_the_selection_right_after_itself()
    {
        var (h, roll) = Lead();
        roll.PointerDown(5, 69); roll.PointerUp();   // 0..48

        roll.Duplicate();

        Assert.Contains(new Note(69, 48, 48), Bar(h, 0, 0));
        Assert.Equal(48, Assert.Single(roll.SelectedNotes).Note.Start);
    }

    [AvaloniaFact]
    public void Delete_removes_the_selection()
    {
        var (h, roll) = Lead();
        roll.SelectAll();

        roll.DeleteSelection();

        Assert.Empty(Bar(h, 0, 0));
        Assert.Empty(Bar(h, 0, 2)); // bar 3 shares the pattern
    }

    [AvaloniaFact]
    public void Velocity_can_be_set_and_painted_and_new_notes_use_the_last_value()
    {
        var (h, roll) = Lead();
        roll.PointerDown(5, 69); roll.PointerUp();
        roll.SetSelectionVelocity(0.5);
        Assert.Contains(new Note(69, 0, 48, 0.5), Bar(h, 0, 0));

        roll.ClearSelection();
        roll.PaintVelocity(50, 0.25, startOfStroke: true);   // over C5 at 48
        Assert.Contains(new Note(72, 48, 48, 0.25), Bar(h, 0, 0));

        h.ViewModel.SelectCell(h.Cell(1, 0));
        roll.PointerDown(0, 60); roll.PointerUp();
        Assert.Equal(0.25, Bar(h, 1, 0)[0].Velocity);
    }

    [AvaloniaFact]
    public void Shared_patterns_are_marked_and_can_be_made_unique()
    {
        var (h, roll) = Lead();
        h.ViewModel.SelectedView = MainViewModel.ViewOptions.First(o => o.Value == 4);
        Assert.True(roll.Bars[0].IsShared);           // pattern 1 is used in bars 1, 3, 5, 7
        Assert.Equal(2 * Bar(h, 0, 0).Length + Bar(h, 0, 1).Length + Bar(h, 0, 3).Length, roll.Notes.Count);

        h.ViewModel.MakePatternUnique(h.Cell(0, 2));
        roll.PointerDown(roll.TicksPerBar * 2 + 5, 69); // A4 in bar 3, now its own copy
        roll.PointerUp();
        roll.DeleteSelection();

        Assert.Contains(new Note(69, 0, 48), Bar(h, 0, 0)); // bar 1 unaffected
        Assert.DoesNotContain(new Note(69, 0, 48), Bar(h, 0, 2));
    }

    [AvaloniaFact]
    public void A_bigger_view_keeps_the_selected_bar_visible()
    {
        var (h, roll) = Lead();
        h.ViewModel.SelectedView = MainViewModel.ViewOptions.First(o => o.Value == 4);

        h.ViewModel.SelectCell(h.Cell(0, 6));

        Assert.Equal(4, roll.FirstBar); // bars 5–8
        h.ViewModel.SelectCell(h.Cell(0, 5));
        Assert.Equal(4, roll.FirstBar); // still visible: no jump
    }

    [AvaloniaFact]
    public void Key_and_scale_are_undoable_song_settings()
    {
        var (h, _) = Lead();

        h.ViewModel.SelectedKey = MainViewModel.KeyOptions[9];
        h.ViewModel.SelectedScale = MainViewModel.ScaleOptions.First(o => o.Value == ScaleType.Minor);
        Assert.Equal((9, ScaleType.Minor), (h.ViewModel.Song.Key, h.ViewModel.Song.Scale));

        h.ViewModel.UndoCommand.Execute(null);
        h.ViewModel.UndoCommand.Execute(null);
        Assert.Equal((0, ScaleType.Chromatic), (h.ViewModel.Song.Key, h.ViewModel.Song.Scale));
    }
}

/// <summary>Computer keyboard, shortcuts and sequence editing, through real key presses where it matters.</summary>
public class KeyboardAndSequenceTests
{
    private static void Press(Harness h, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        h.Window.KeyPress(key, modifiers, PhysicalKey.None, null);
        h.Pump();
    }

    private static void Release(Harness h, Key key)
    {
        h.Window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
        h.Pump();
    }

    [AvaloniaFact]
    public void Letter_keys_play_notes_while_held()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(2, 0)); // bass: no effects, so silence really is silence

        Press(h, Key.Z);
        Assert.True(h.Output.PullPeak(44100) > 0.05f);
        Assert.True(h.Output.PullPeak(4096) > 0.05f); // still sounding after a second
        Release(h, Key.Z);
        h.Output.PullPeak(44100);

        Assert.Equal(0f, h.Output.PullPeak(4096));
        Assert.False(h.ViewModel.History.CanUndo); // playing isn't editing
    }

    [AvaloniaFact]
    public void Step_input_writes_notes_and_chords_at_the_cursor()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(1, 0));
        h.ViewModel.StepInput = true;
        h.ViewModel.Roll.SetCursor(0);

        Press(h, Key.Z); Release(h, Key.Z);           // C3 at 0
        Press(h, Key.C); Press(h, Key.B);             // E3 + G3 together at 24
        Release(h, Key.C); Release(h, Key.B);
        Press(h, Key.X); Release(h, Key.X);           // D3 at 48

        var notes = h.ViewModel.Song.Channels[1].PatternAt(0)!.Notes.OrderBy(n => n.Start).ThenBy(n => n.Pitch).ToArray();
        Assert.Equal([new Note(48, 0, 24), new Note(52, 24, 24), new Note(55, 24, 24), new Note(50, 48, 24)], notes);

        h.ViewModel.UndoCommand.Execute(null);        // the D
        h.ViewModel.UndoCommand.Execute(null);        // the chord, in one go
        Assert.Single(h.ViewModel.Song.Channels[1].PatternAt(0)!.Notes);
    }

    [AvaloniaFact]
    public void Typing_in_a_text_box_never_plays_or_writes_notes()
    {
        var h = new Harness();
        h.ViewModel.StepInput = true;
        var name = h.Window.GetVisualDescendantsOfType<TextBox>().First(t => t.Classes.Contains("songName"));
        name.Focus();
        h.Pump();

        Press(h, Key.Z); Release(h, Key.Z);

        Assert.False(h.ViewModel.History.CanUndo);
        Assert.Equal(0f, h.Output.PullPeak(4096));
    }

    [AvaloniaFact]
    public void Page_keys_change_the_keyboard_octave()
    {
        var h = new Harness();
        Press(h, Key.PageUp);
        Assert.Equal("C4", h.ViewModel.OctaveLabel);
        Press(h, Key.PageDown);
        Press(h, Key.PageDown);
        Assert.Equal("C2", h.ViewModel.OctaveLabel);
    }

    [AvaloniaFact]
    public void Roll_shortcuts_work_from_the_keyboard()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(0, 0));
        h.ViewModel.ActiveArea = MainViewModel.Area.Roll;
        var roll = h.ViewModel.Roll;

        Press(h, Key.A, RawInputModifiers.Control);
        Assert.Equal(7, roll.SelectionCount);
        Press(h, Key.Up);
        Assert.Contains(new Note(70, 0, 48), h.ViewModel.Song.Channels[0].PatternAt(0)!.Notes);
        Press(h, Key.Escape);
        Assert.False(roll.HasSelection);
        Press(h, Key.Z, RawInputModifiers.Control); // undo still reaches the window's key bindings
        Assert.Contains(new Note(69, 0, 48), h.ViewModel.Song.Channels[0].PatternAt(0)!.Notes);
    }

    [AvaloniaFact]
    public void Sequence_range_can_be_copied_pasted_and_cleared()
    {
        var h = new Harness();
        var vm = h.ViewModel;
        vm.ClickCell(h.Cell(0, 0), shift: false);
        vm.ClickCell(h.Cell(2, 1), shift: true); // channels 1–3, bars 1–2
        Assert.True(h.Cell(1, 1).IsInRange);

        vm.Copy();
        vm.ClickCell(h.Cell(0, 6), shift: false);
        vm.Paste();

        Assert.Equal([1, 2], vm.Song.Channels[0].Sequence[6..8]);
        Assert.Equal([0, 0], vm.Song.Channels[1].Sequence[6..8]);
        Assert.Equal([1, 2], vm.Song.Channels[2].Sequence[6..8]);

        vm.ClickCell(h.Cell(0, 6), shift: false);
        vm.ClickCell(h.Cell(0, 7), shift: true);
        vm.DeleteSelection();
        Assert.Equal([0, 0], vm.Song.Channels[0].Sequence[6..8]);

        vm.UndoCommand.Execute(null);
        vm.UndoCommand.Execute(null);
        Assert.Equal([1, 3], vm.Song.Channels[0].Sequence[6..8]);
    }

    [AvaloniaFact]
    public void Inserting_and_deleting_bars_shifts_every_channel()
    {
        var h = new Harness();
        var vm = h.ViewModel;
        int[] lead = (int[])vm.Song.Channels[0].Sequence.Clone();

        vm.InsertBar(2);
        Assert.Equal(9, vm.Song.BarCount);
        Assert.Equal([lead[0], lead[1], 0, lead[2]], vm.Song.Channels[0].Sequence[..4]);
        Assert.Equal(9, vm.Song.LoopLength); // whole-song loop grows along

        vm.DeleteBar(0);
        Assert.Equal([lead[1], 0, lead[2]], vm.Song.Channels[0].Sequence[..3]);

        vm.UndoCommand.Execute(null);
        vm.UndoCommand.Execute(null);
        Assert.Equal(lead, vm.Song.Channels[0].Sequence);
    }

    [AvaloniaFact]
    public void Losing_focus_releases_held_notes()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(2, 0));
        Press(h, Key.Z);

        h.ViewModel.ReleaseAllKeys();
        h.Output.PullPeak(44100);

        Assert.Equal(0f, h.Output.PullPeak(4096));
    }
}
