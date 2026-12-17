using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using BadBox.App.ViewModels;
using BadBox.App.Views;
using BadBox.Core;

namespace BadBox.App.Tests;

public class ChannelTests
{
    [AvaloniaFact]
    public void Add_channel_appends_a_row_selects_it_and_undoes()
    {
        var h = new Harness();
        int before = h.ViewModel.Channels.Count;

        h.ViewModel.AddChannelCommand.Execute(null);

        Assert.Equal(before + 1, h.ViewModel.Channels.Count);
        Assert.Same(h.ViewModel.Song.Channels[^1], h.ViewModel.SelectedCell!.Row.Channel);
        Assert.Equal(h.ViewModel.Song.BarCount, h.ViewModel.Channels[^1].Cells.Count);

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Equal(before, h.ViewModel.Channels.Count);
        h.ViewModel.RedoCommand.Execute(null);
        Assert.Equal(before + 1, h.ViewModel.Channels.Count);
    }

    [AvaloniaFact]
    public void Delete_channel_and_undo_restores_it_with_its_patterns()
    {
        var h = new Harness();
        var bass = h.ViewModel.Song.Channels[2];
        int[] sequence = (int[])bass.Sequence.Clone();

        h.ViewModel.DeleteChannel(h.ViewModel.Channels[2]);
        Assert.DoesNotContain(bass, h.ViewModel.Song.Channels);

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Same(bass, h.ViewModel.Song.Channels[2]);
        Assert.Equal(sequence, bass.Sequence);
        Assert.Equal(4, bass.Patterns.Count);
    }

    [AvaloniaFact]
    public void The_last_channel_cannot_be_deleted()
    {
        var h = new Harness();
        while (h.ViewModel.Channels.Count > 1)
            h.ViewModel.DeleteChannel(h.ViewModel.Channels[0]);

        h.ViewModel.DeleteChannel(h.ViewModel.Channels[0]);

        Assert.Single(h.ViewModel.Song.Channels);
    }

    [AvaloniaFact]
    public void Duplicate_makes_an_independent_copy_below()
    {
        var h = new Harness();
        var lead = h.ViewModel.Song.Channels[0];

        h.ViewModel.DuplicateChannel(h.ViewModel.Channels[0]);
        var copy = h.ViewModel.Song.Channels[1];
        copy.Patterns[0].Add(new Note(100, 0, 24));

        Assert.Equal("Lead copy", copy.Name);
        Assert.DoesNotContain(new Note(100, 0, 24), lead.Patterns[0].Notes);
    }

    [AvaloniaFact]
    public void Undoing_a_note_edit_still_works_after_channels_were_rebuilt()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(1, 0));
        h.ViewModel.AddNote(new Note(60, 0, 24));
        h.ViewModel.AddChannelCommand.Execute(null); // rebuilds every row and cell

        h.ViewModel.UndoCommand.Execute(null); // undo add channel
        h.ViewModel.UndoCommand.Execute(null); // undo add note

        Assert.Equal(0, h.ViewModel.Song.Channels[1].Sequence[0]);
        Assert.Same(h.ViewModel.Song.Channels[1], h.ViewModel.SelectedCell!.Row.Channel);
        Assert.Empty(h.ViewModel.SelectedNotes);
    }
}

public class SongShapeTests
{
    [AvaloniaFact]
    public void More_bars_extend_every_channel_and_a_whole_song_loop()
    {
        var h = new Harness();

        h.ViewModel.BarCount = 12;

        Assert.All(h.ViewModel.Channels, row => Assert.Equal(12, row.Cells.Count));
        Assert.Equal(12, h.ViewModel.Bars.Count);
        Assert.Equal((0, 12), (h.ViewModel.Song.LoopStart, h.ViewModel.Song.LoopLength));
    }

    [AvaloniaFact]
    public void Fewer_bars_then_undo_brings_back_the_cut_patterns()
    {
        var h = new Harness();
        int[] leadBefore = (int[])h.ViewModel.Song.Channels[0].Sequence.Clone();

        h.ViewModel.BarCount = 2;
        Assert.Equal(2, h.ViewModel.Song.Channels[0].Sequence.Length);

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Equal(leadBefore, h.ViewModel.Song.Channels[0].Sequence);
    }

    [AvaloniaFact]
    public void Beats_per_bar_changes_the_piano_roll_length()
    {
        var h = new Harness();

        h.ViewModel.BeatsPerBar = 3;
        h.Pump();

        Assert.Equal(3 * Song.TicksPerBeat, h.ViewModel.Roll.TicksPerBar);
        h.ViewModel.UndoCommand.Execute(null);
        h.Pump();
        Assert.Equal(4 * Song.TicksPerBeat, h.ViewModel.Roll.TicksPerBar);
    }

    [AvaloniaFact]
    public void Dragging_across_bar_numbers_sets_the_loop()
    {
        var h = new Harness();
        var strip = h.Window.FindControl<Border>("BarStrip")!;
        Point At(int bar) => strip.TranslatePoint(new Point((bar + 0.5) * MainWindow.BarWidth, 13), h.Window)!.Value;

        h.Window.MouseDown(At(5), MouseButton.Left);
        h.Window.MouseMove(At(3));
        h.Window.MouseMove(At(2));
        h.Window.MouseUp(At(2), MouseButton.Left);
        h.Pump();

        Assert.Equal((2, 4), (h.ViewModel.Song.LoopStart, h.ViewModel.Song.LoopLength));
        Assert.Equal("Loop: bars 3–6", h.ViewModel.LoopLabel);
        Assert.Equal([false, false, true, true, true, true, false, false], h.ViewModel.Bars.Select(b => b.IsInLoop));

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Equal("Loop: whole song", h.ViewModel.LoopLabel);
    }

    [AvaloniaFact]
    public void Triplet_grid_snaps_notes_to_thirds_of_a_beat()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(1, 0));
        h.ViewModel.SelectedGrid = h.ViewModel.GridOptions.First(g => g.PerBeat == 3);
        h.Pump();

        h.Window.MouseDown(h.RollPoint(60, 32 + 10), MouseButton.Left); // inside the 2nd triplet of beat 1
        h.Window.MouseUp(h.RollPoint(60, 32 + 10), MouseButton.Left);
        h.Pump();

        Assert.Equal([new Note(60, 32, 32)], h.ViewModel.SelectedNotes.ToArray());
    }
}

public class EditorPanelTests
{
    [AvaloniaFact]
    public void Dragging_a_slider_is_one_undo_step()
    {
        var h = new Harness();
        var editor = h.ViewModel.Editor!;
        double original = editor.Volume.Value;

        foreach (double v in (double[])[0.7, 0.6, 0.5, 0.4])
            editor.Volume.Position = v;
        Assert.Equal("40%", editor.Volume.Text);

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Equal(original, h.ViewModel.Song.Channels[0].Volume);
        Assert.False(h.ViewModel.History.CanUndo);
    }

    [AvaloniaFact]
    public void Undoing_an_instrument_change_reselects_that_channel()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(2, 0));
        h.ViewModel.Editor!.Detune.SetValue(25);
        h.ViewModel.SelectCell(h.Cell(0, 0));

        h.ViewModel.UndoCommand.Execute(null);

        Assert.Same(h.ViewModel.Song.Channels[2], h.ViewModel.Editor!.Channel);
        Assert.Equal(0, h.ViewModel.Editor.Detune.Value);
        Assert.Equal("0 ct", h.ViewModel.Editor.Detune.Text);
    }

    [AvaloniaFact]
    public void Envelope_sliders_use_a_curved_time_scale()
    {
        var scale = new ParamScale.Curved(0.001, 3);
        Assert.Equal(0.001, scale.ToValue(0), 4);
        Assert.Equal(3.0, scale.ToValue(1), 4);
        Assert.InRange(scale.ToValue(0.5), 0.3, 0.4); // the first half of the slider covers 0-0.4 s
        Assert.Equal(0.25, scale.ToValue(scale.ToPosition(0.25)), 6);
        Assert.Equal("150 ms", Units.Seconds.Format(0.15));
        Assert.Equal("1.50 s", Units.Seconds.Format(1.5));
    }

    [AvaloniaFact]
    public void Pan_reads_left_centre_right()
    {
        var h = new Harness();
        var editor = h.ViewModel.Editor!;

        editor.Pan.SetValue(-0.5);
        Assert.Equal("L 50", editor.Pan.Text);
        editor.Pan.SetValue(0);
        Assert.Equal("C", editor.Pan.Text);
        editor.Pan.SetValue(1);
        Assert.Equal("R 100", editor.Pan.Text);
    }

    [AvaloniaFact]
    public void Preview_uses_the_channel_pan()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(2, 0)); // the bass: no stereo effects (reverb would spread to both sides)
        h.ViewModel.Editor!.Pan.SetValue(-1);

        h.ViewModel.AddNote(new Note(60, 0, 48));

        var buffer = new float[8192];
        h.Output.Source!.Read(buffer);
        float right = buffer.Where((_, i) => i % 2 == 1).Max(Math.Abs);
        float left = buffer.Where((_, i) => i % 2 == 0).Max(Math.Abs);
        Assert.True(left > 0.05f);
        Assert.Equal(0f, right);
    }
}

public class PlaybackSyncTests
{
    [AvaloniaFact]
    public void Edits_while_playing_reach_the_audio_thread()
    {
        var h = new Harness();
        // Only bar 1 of a brand-new channel has a note, and everything else is muted.
        foreach (var row in h.ViewModel.Channels)
            row.Muted = true;
        h.ViewModel.AddChannelCommand.Execute(null);
        h.ViewModel.SetLoop(0, 0);
        h.ViewModel.TogglePlayCommand.Execute(null);
        Assert.True(h.ViewModel.IsPlaying);
        Assert.True(h.Output.PullPeak(44100) < 0.001f); // silence: nothing to play yet

        h.ViewModel.SelectCell(h.ViewModel.Channels[^1].Cells[0]);
        h.ViewModel.AddNote(new Note(69, 0, 4 * Song.TicksPerBeat));
        h.Output.PullPeak(4096); // let the preview finish
        h.Output.PullPeak(44100);

        Assert.True(h.Output.PullPeak(44100) > 0.05f); // the song itself now plays the new note
    }
}

public class RegressionTests
{
    [AvaloniaFact]
    public void Clicking_around_channels_never_changes_instruments_or_records_edits()
    {
        // Bug found while building Phase 1: switching the panel's channel let the waveform box write the
        // previous channel's waveform into the new one.
        var h = new Harness();
        var before = h.ViewModel.Song.Channels.Select(c => SongSerializer.ToJson(new Song { Channels = [c] })).ToArray();

        foreach (int channel in (int[])[2, 0, 3, 1, 2, 3, 0])
        {
            h.ViewModel.SelectCell(h.Cell(channel, channel));
            h.Pump();
        }

        var after = h.ViewModel.Song.Channels.Select(c => SongSerializer.ToJson(new Song { Channels = [c] })).ToArray();
        Assert.Equal(before, after);
        Assert.False(h.ViewModel.History.CanUndo);
    }

    [AvaloniaFact]
    public void Channel_menu_items_are_wired_to_their_row()
    {
        var h = new Harness();
        var menuButton = h.Window.GetVisualDescendantsOfType<Button>().First(b => Equals(ToolTip.GetTip(b), "More"));
        var flyout = (MenuFlyout)menuButton.Flyout!;
        flyout.ShowAt(menuButton);
        h.Pump();

        var duplicate = flyout.Items.OfType<MenuItem>().First(i => Equals(i.Header, "Duplicate channel"));
        Assert.NotNull(duplicate.Command);
        duplicate.Command!.Execute(null);
        flyout.Hide();

        Assert.Equal("Lead copy", h.ViewModel.Song.Channels[1].Name);
    }
}
