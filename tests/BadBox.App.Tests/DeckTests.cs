using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using BadBox.App.Controls;

namespace BadBox.App.Tests;

/// <summary>The top deck: master knob, song display, loop switch, stop.</summary>
public class DeckTests
{
    private static Point CentreOf(Harness h, Avalonia.Controls.Control control) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), h.Window)!.Value;

    [AvaloniaFact]
    public void Dragging_the_master_knob_is_one_undo_step()
    {
        var h = new Harness();
        var knob = h.Window.GetVisualDescendantsOfType<Knob>().Single(k => k.Name == "MasterKnob");
        var centre = CentreOf(h, knob);
        Assert.Equal(0.8, h.ViewModel.Song.MasterVolume, 6);

        h.Window.MouseDown(centre, MouseButton.Left);
        h.Window.MouseMove(centre - new Point(0, Knob.DragRange * 0.05));
        h.Window.MouseMove(centre - new Point(0, Knob.DragRange * 0.1));
        h.Window.MouseUp(centre - new Point(0, Knob.DragRange * 0.1), MouseButton.Left);
        h.Pump();

        Assert.Equal(0.9, h.ViewModel.Song.MasterVolume, 6);
        h.ViewModel.UndoCommand.Execute(null);
        Assert.Equal(0.8, h.ViewModel.Song.MasterVolume, 6);
    }

    [AvaloniaFact]
    public void Tempo_and_beats_change_on_the_song_display()
    {
        var h = new Harness();
        var bpm = h.Window.GetVisualDescendantsOfType<LcdField>().Single(f => f.Name == "BpmField");
        var beats = h.Window.GetVisualDescendantsOfType<LcdField>().Single(f => f.Name == "BeatsField");
        double tempo = h.ViewModel.Song.Tempo;

        h.Window.MouseWheel(CentreOf(h, bpm), new Vector(0, 1));
        h.Pump();
        Assert.Equal(tempo + 1, h.ViewModel.Song.Tempo);

        var centre = CentreOf(h, bpm);
        h.Window.MouseDown(centre, MouseButton.Left);
        h.Window.MouseMove(centre - new Point(0, LcdField.PixelsPerStep * 5));
        h.Window.MouseUp(centre - new Point(0, LcdField.PixelsPerStep * 5), MouseButton.Left);
        h.Pump();
        Assert.Equal(tempo + 6, h.ViewModel.Song.Tempo);

        h.Window.MouseWheel(CentreOf(h, beats), new Vector(0, -1));
        h.Pump();
        Assert.Equal(3, h.ViewModel.Song.BeatsPerBar);
    }

    [AvaloniaFact]
    public void Typing_a_tempo_on_the_display()
    {
        var h = new Harness();
        var bpm = h.Window.GetVisualDescendantsOfType<LcdField>().Single(f => f.Name == "BpmField");

        bpm.BeginTyping();
        h.Pump();
        h.Window.KeyTextInput("90");
        h.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        h.Pump();

        Assert.Equal(90, h.ViewModel.Song.Tempo);
    }

    [AvaloniaFact]
    public void Position_shows_bar_and_beat()
    {
        var h = new Harness();
        Assert.Equal("001.01", h.ViewModel.PositionText);

        h.ViewModel.SetLoop(4, 5);
        Assert.Equal("005.01", h.ViewModel.PositionText); // where Play will start

        h.ViewModel.LoopPlayback = false;
        Assert.Equal("001.01", h.ViewModel.PositionText); // loop off plays from bar 1
    }

    [AvaloniaFact]
    public void With_loop_off_the_song_plays_once_and_stops_by_itself()
    {
        var h = new Harness();
        h.ViewModel.BarCount = 1;
        h.ViewModel.LoopPlayback = false;

        h.ViewModel.TogglePlayCommand.Execute(null);
        Assert.True(h.ViewModel.IsPlaying);
        double seconds = 60.0 / h.ViewModel.Song.Tempo * h.ViewModel.Song.BeatsPerBar + 3; // one bar plus release tails
        for (int i = 0; i < seconds * 44100 / 4096 + 1; i++)
            h.Output.PullPeak();
        var until = DateTime.UtcNow.AddMilliseconds(300); // let the playhead timer (every 30 ms) notice
        while (h.ViewModel.IsPlaying && DateTime.UtcNow < until)
        {
            h.Pump();
            Thread.Sleep(10);
        }

        Assert.False(h.ViewModel.IsPlaying);
    }

    [AvaloniaFact]
    public void Stop_stops_and_does_nothing_when_stopped()
    {
        var h = new Harness();
        h.ViewModel.StopCommand.Execute(null);
        Assert.False(h.ViewModel.IsPlaying);

        h.ViewModel.TogglePlayCommand.Execute(null);
        h.ViewModel.StopCommand.Execute(null);
        Assert.False(h.ViewModel.IsPlaying);
    }
}
