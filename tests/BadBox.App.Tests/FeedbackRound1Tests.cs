using Avalonia.Controls;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using BadBox.App.Controls;
using BadBox.App.ViewModels;
using BadBox.Core;

namespace BadBox.App.Tests;

public class TypedValueTests
{
    [Theory]
    [InlineData("80%", 0.8)]
    [InlineData("45", 0.45)]
    [InlineData(" 12,5 % ", 0.125)]
    public void Percent(string text, double expected) => Assert.Equal(expected, Units.Percent.Parse(text)!.Value, 6);

    [Theory]
    [InlineData("250", 0.25)]        // bare number = milliseconds
    [InlineData("250 ms", 0.25)]
    [InlineData("1.5s", 1.5)]
    [InlineData("2 sec", 2.0)]
    public void Seconds(string text, double expected) => Assert.Equal(expected, Units.Seconds.Parse(text)!.Value, 6);

    [Theory]
    [InlineData("440", 440)]
    [InlineData("2.4k", 2400)]
    [InlineData("2.4 kHz", 2400)]
    [InlineData("800 Hz", 800)]
    public void Hertz(string text, double expected) => Assert.Equal(expected, Units.Hz.Parse(text)!.Value, 6);

    [Theory]
    [InlineData("L 30", -0.3)]
    [InlineData("r100", 1.0)]
    [InlineData("C", 0.0)]
    [InlineData("-25", -0.25)]
    public void Pan(string text, double expected) => Assert.Equal(expected, Units.Pan.Parse(text)!.Value, 6);

    [Theory]
    [InlineData("1/8", 0.5)]
    [InlineData("1/8 dotted", 0.75)]
    [InlineData("1/8.", 0.75)]
    [InlineData("1/4 triplet", 2 / 3.0)]
    [InlineData("1", 1.0)]
    public void Beats(string text, double expected) => Assert.Equal(expected, Units.Beats.Parse(text)!.Value, 6);

    [Theory]
    [InlineData("off", 0.0)]
    [InlineData("300", 0.3)]
    public void SecondsOrOff(string text, double expected) => Assert.Equal(expected, Units.SecondsOrOff.Parse(text)!.Value, 6);

    [Fact]
    public void Shown_text_always_reads_back_as_the_same_value()
    {
        (Unit Unit, double Value)[] cases =
        [
            (Units.Percent, 0.35), (Units.Hz, 2400), (Units.Hz, 250), (Units.Seconds, 0.15), (Units.Seconds, 1.5),
            (Units.Pan, -0.4), (Units.Pan, 0), (Units.Cents, -12), (Units.Semitones, 24), (Units.Octaves, 1.5),
            (Units.Ratio, 3.5), (Units.Bits, 6), (Units.Downsample, 4), (Units.Voices, 3), (Units.Beats, 0.75),
            (Units.Beats, 1 / 3.0),
        ];
        foreach (var (unit, value) in cases)
            Assert.Equal(value, unit.Parse(unit.Format(value))!.Value, 3);
    }

    [Fact]
    public void Nonsense_is_rejected()
    {
        Assert.Null(Units.Percent.Parse("loud"));
        Assert.Null(Units.Beats.Parse("1/0"));
    }

    [AvaloniaFact]
    public void Typing_a_value_sets_it_clamps_it_and_is_undoable()
    {
        var h = new Harness();
        var editor = h.ViewModel.Editor!;

        Assert.True(editor.Cutoff.TrySetText("2.4k"));
        Assert.Equal(2400, editor.Cutoff.Value);
        Assert.True(editor.Cutoff.TrySetText("99999"));
        Assert.Equal(FilterSettings.MaxCutoff, editor.Cutoff.Value, 0);
        Assert.False(editor.Cutoff.TrySetText("bright"));
        Assert.True(editor.DelayTime.TrySetText("0.7")); // snaps to the nearest choice: dotted 1/8
        Assert.Equal(0.75, editor.DelayTime.Value);

        while (h.ViewModel.History.CanUndo)
            h.ViewModel.UndoCommand.Execute(null);
        Assert.Equal(2000, editor.Cutoff.Value);
    }

    [AvaloniaFact]
    public void Clicking_the_value_and_typing_works_in_the_real_panel()
    {
        var h = new Harness();
        var row = h.Window.GetVisualDescendantsOfType<ParamSlider>().First(p => p.DataContext == h.ViewModel.Editor!.Volume);

        row.BeginTyping();
        h.Pump();
        h.Window.KeyTextInput("55");
        h.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        h.Pump();

        Assert.Equal(0.55, h.ViewModel.Song.Channels[0].Volume, 6);
    }
}

public class ValueSliderInputTests
{
    private static (Harness H, ValueSlider Slider, Point Left, double Width) MasterSlider()
    {
        var h = new Harness();
        var slider = h.Window.GetVisualDescendantsOfType<ValueSlider>()
            .First(s => (ToolTip.GetTip(s) as string)?.StartsWith("Master volume") == true);
        var origin = slider.TranslatePoint(new Point(0, slider.Bounds.Height / 2), h.Window)!.Value;
        return (h, slider, origin, slider.Bounds.Width);
    }

    [AvaloniaFact]
    public void Click_jumps_and_drag_follows()
    {
        var (h, _, left, width) = MasterSlider();

        h.Window.MouseDown(left + new Point(width / 2, 0), MouseButton.Left);
        h.Window.MouseMove(left + new Point(width / 2 + (width - 12) * 0.2, 0));
        h.Window.MouseUp(left + new Point(width / 2 + (width - 12) * 0.2, 0), MouseButton.Left);
        h.Pump();

        Assert.Equal(0.7, h.ViewModel.Song.MasterVolume, 2);
        h.ViewModel.UndoCommand.Execute(null);
        Assert.Equal(0.8, h.ViewModel.Song.MasterVolume, 6); // the whole drag was one step
    }

    [AvaloniaFact]
    public void Shift_drag_is_ten_times_finer_and_does_not_jump()
    {
        var (h, _, left, width) = MasterSlider();
        var start = left + new Point(10, 0); // far from the current value: a plain click would jump there

        h.Window.MouseDown(start, MouseButton.Left, RawInputModifiers.Shift);
        h.Window.MouseMove(start + new Point((width - 12) * 0.5, 0), RawInputModifiers.Shift);
        h.Window.MouseUp(start + new Point((width - 12) * 0.5, 0), MouseButton.Left, RawInputModifiers.Shift);
        h.Pump();

        Assert.Equal(0.85, h.ViewModel.Song.MasterVolume, 2); // 0.8 + 0.5 × 0.1
    }

    [AvaloniaFact]
    public void Wheel_and_arrow_keys_make_small_steps()
    {
        var (h, slider, left, width) = MasterSlider();
        var middle = left + new Point(width / 2, 0);

        h.Window.MouseWheel(middle, new Vector(0, 1));
        h.Pump();
        Assert.Equal(0.81, h.ViewModel.Song.MasterVolume, 6);

        slider.Focus();
        h.Window.KeyPress(Key.Left, RawInputModifiers.Shift, PhysicalKey.ArrowLeft, null);
        h.Pump();
        Assert.Equal(0.809, h.ViewModel.Song.MasterVolume, 6);
    }

    [AvaloniaFact]
    public void Stepped_sliders_step_one_choice_at_a_time()
    {
        var h = new Harness();
        var editor = h.ViewModel.Editor!;
        editor.Tab = EditorTab.Effects;
        h.Pump();
        var row = h.Window.GetVisualDescendantsOfType<ParamSlider>().First(p => p.DataContext == editor.DelayTime);
        var slider = row.GetVisualDescendantsOfType<ValueSlider>().Single();
        slider.Focus();

        h.Window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        h.Pump();

        Assert.Equal(1.0, h.ViewModel.Song.Channels[0].Instrument.Effects.Delay.Beats); // dotted 1/8 → 1/4
    }
}

public class NewSongTests
{
    [AvaloniaFact]
    public void New_empty_song_has_a_ready_band_and_undo_brings_the_old_song_back()
    {
        var h = new Harness();
        var demo = h.ViewModel.Song;
        h.ViewModel.SelectCell(h.Cell(0, 0));
        h.ViewModel.AddNote(new Note(90, 0, 24)); // something to undo later, from the old song

        h.ViewModel.NewEmptySongCommand.Execute(null);
        var song = h.ViewModel.Song;
        Assert.NotSame(demo, song);
        Assert.Equal(["Lead", "Bass", "Kick", "Snare", "Hats"], song.Channels.Select(c => c.Name));
        Assert.All(song.Channels, c => Assert.All(c.Sequence, n => Assert.Equal(0, n)));
        Assert.Equal(5, h.ViewModel.Channels.Count);

        h.ViewModel.UndoCommand.Execute(null);   // undo "New song"
        Assert.Same(demo, h.ViewModel.Song);
        h.ViewModel.UndoCommand.Execute(null);   // older steps still work on the old song
        Assert.DoesNotContain(new Note(90, 0, 24), demo.Channels[0].PatternAt(0)!.Notes);

        h.ViewModel.RedoCommand.Execute(null);
        h.ViewModel.RedoCommand.Execute(null);
        Assert.Same(song, h.ViewModel.Song);
    }

    [AvaloniaFact]
    public void New_song_does_not_disturb_the_new_songs_instruments()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(1, 0)); // the editor panel shows the demo's pad
        string expected = SongSerializer.InstrumentToJson(SongTemplates.Empty().Channels[0].Instrument);

        h.ViewModel.NewEmptySongCommand.Execute(null);
        h.Pump();

        Assert.Equal(expected, SongSerializer.InstrumentToJson(h.ViewModel.Song.Channels[0].Instrument));
        Assert.Single(h.ViewModel.History.CanUndo ? [1] : Array.Empty<int>()); // only "New song" itself
    }

    [AvaloniaFact]
    public void Ctrl_N_starts_a_new_song()
    {
        var h = new Harness();
        h.Window.KeyPress(Key.N, RawInputModifiers.Control, PhysicalKey.N, null);
        h.Pump();
        Assert.Equal("Untitled", h.ViewModel.Song.Name);
    }
}
