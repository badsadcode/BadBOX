using Avalonia.Headless.XUnit;
using BadBox.Core;
using BadBox.Midi;

namespace BadBox.App.Tests;

/// <summary>A MIDI keyboard the test presses. Like real devices, it raises events outside the UI's flow.</summary>
public sealed class FakeMidiKeyboard : IMidiKeyboard
{
    public event Action<int, int>? NoteOn;
    public event Action<int>? NoteOff;
    public string? UnavailableReason => null;
    public string? OpenDevice { get; private set; }
    public IReadOnlyList<string> DeviceNames() => ["Test Keys 49"];
    public bool Open(string name, out string error) { OpenDevice = name; error = ""; return true; }
    public void Close() => OpenDevice = null;
    public void Dispose() => Close();
    public void Press(int pitch, int velocity) => NoteOn?.Invoke(pitch, velocity);
    public void Release(int pitch) => NoteOff?.Invoke(pitch);
}

public class RecordingTests
{
    private const int Rate = 44100;

    /// <summary>
    /// Harmony bar 1 (empty) selected, looping bar 1 only at 120 BPM: one tick = 60 / (120 × 96) s = 229.6875 samples.
    /// </summary>
    private static Harness Setup(double latency = 0, IMidiKeyboard? midi = null)
    {
        var h = new Harness(latencySeconds: latency, midi: midi);
        h.ViewModel.Tempo = 120;
        h.ViewModel.SetLoop(0, 0);
        foreach (var row in h.ViewModel.Channels)
            row.Muted = true; // quieter test; muting doesn't stop recording
        h.ViewModel.SelectCell(h.Cell(1, 0));
        h.ViewModel.History.Clear();
        return h;
    }

    /// <summary>Lets the song play for a number of ticks (the audio thread's clock).</summary>
    private static void PlayTicks(Harness h, double ticks) => h.Output.PullPeak((int)(ticks * 229.6875));

    private static Note[] Harmony(Harness h) => h.ViewModel.Song.Channels[1].PatternAt(0)?.Notes.ToArray() ?? [];

    [AvaloniaFact]
    public void Played_notes_land_where_they_were_played_snapped_to_the_grid()
    {
        var h = Setup();
        h.ViewModel.IsRecording = true;
        h.ViewModel.TogglePlayCommand.Execute(null);

        PlayTicks(h, 100);                         // about beat 2
        h.ViewModel.KeyboardNoteDown(1, 0);        // C3
        PlayTicks(h, 45);                          // about an eighth
        h.ViewModel.KeyboardNoteUp(1);

        Assert.Equal([new Note(48, 96, 48)], Harmony(h));
    }

    [AvaloniaFact]
    public void Without_quantize_the_exact_timing_is_kept()
    {
        var h = Setup();
        h.ViewModel.Quantize = false;
        h.ViewModel.IsRecording = true;
        h.ViewModel.TogglePlayCommand.Execute(null);

        PlayTicks(h, 100);
        h.ViewModel.KeyboardNoteDown(1, 0);
        PlayTicks(h, 45);
        h.ViewModel.KeyboardNoteUp(1);

        var note = Assert.Single(Harmony(h));
        Assert.InRange(note.Start, 97, 104);   // not snapped to 96
        Assert.InRange(note.Length, 40, 50);
    }

    [AvaloniaFact]
    public void Output_latency_is_subtracted_so_notes_land_where_they_were_heard()
    {
        var h = Setup(latency: 0.125); // = 24 ticks at 120 BPM
        h.ViewModel.Quantize = false;
        h.ViewModel.IsRecording = true;
        h.ViewModel.TogglePlayCommand.Execute(null);

        PlayTicks(h, 124);
        h.ViewModel.KeyboardNoteDown(1, 0);
        PlayTicks(h, 48);
        h.ViewModel.KeyboardNoteUp(1);

        Assert.InRange(Assert.Single(Harmony(h)).Start, 97, 104); // ~124 - 24
    }

    [AvaloniaFact]
    public void A_whole_take_is_one_undo_step()
    {
        var h = Setup();
        h.ViewModel.IsRecording = true;
        h.ViewModel.TogglePlayCommand.Execute(null);

        foreach (int semitone in (int[])[0, 4, 7])
        {
            h.ViewModel.KeyboardNoteDown(semitone, semitone);
            PlayTicks(h, 24);
            h.ViewModel.KeyboardNoteUp(semitone);
            PlayTicks(h, 24);
        }
        Assert.Equal(3, Harmony(h).Length);

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Empty(Harmony(h));
        Assert.False(h.ViewModel.History.CanUndo);
    }

    [AvaloniaFact]
    public void A_note_held_across_the_loop_restart_ends_at_the_loop_end()
    {
        var h = Setup();
        h.ViewModel.IsRecording = true;
        h.ViewModel.TogglePlayCommand.Execute(null);

        PlayTicks(h, 336);                        // last eighth of the bar
        h.ViewModel.KeyboardNoteDown(1, 0);
        PlayTicks(h, 96);                         // the loop restarts meanwhile
        h.ViewModel.KeyboardNoteUp(1);

        Assert.Equal([new Note(48, 336, 48)], Harmony(h));
    }

    [AvaloniaFact]
    public void Stopping_while_a_key_is_held_still_keeps_the_note()
    {
        var h = Setup();
        h.ViewModel.IsRecording = true;
        h.ViewModel.TogglePlayCommand.Execute(null);

        PlayTicks(h, 48);
        h.ViewModel.KeyboardNoteDown(1, 0);
        PlayTicks(h, 48);
        h.ViewModel.TogglePlayCommand.Execute(null); // stop

        Assert.Equal([new Note(48, 48, 48)], Harmony(h));
    }

    [AvaloniaFact]
    public void Without_record_mode_playing_along_writes_nothing()
    {
        var h = Setup();
        h.ViewModel.TogglePlayCommand.Execute(null);

        h.ViewModel.KeyboardNoteDown(1, 0);
        PlayTicks(h, 48);
        h.ViewModel.KeyboardNoteUp(1);

        Assert.Empty(Harmony(h));
    }

    [AvaloniaFact]
    public void Midi_keys_play_and_record_with_their_velocity()
    {
        var midi = new FakeMidiKeyboard();
        var h = Setup(midi: midi);
        h.ViewModel.RefreshMidiDevices();
        h.ViewModel.SelectedMidiDevice = "Test Keys 49";
        Assert.Equal("Test Keys 49", midi.OpenDevice);
        h.ViewModel.IsRecording = true;
        h.ViewModel.TogglePlayCommand.Execute(null);

        PlayTicks(h, 192);
        midi.Press(64, 64);
        h.Pump();                                 // MIDI events arrive via the UI thread
        PlayTicks(h, 96);
        midi.Release(64);
        h.Pump();

        var note = Assert.Single(Harmony(h));
        Assert.Equal((64, 192, 96), (note.Pitch, note.Start, note.Length));
        Assert.Equal(64 / 127.0, note.Velocity, 3);
    }

    [AvaloniaFact]
    public void Midi_keys_are_heard_when_not_recording()
    {
        var midi = new FakeMidiKeyboard();
        var h = Setup(midi: midi);
        h.ViewModel.SelectCell(h.Cell(2, 0)); // bass: no effects, so silence is silence

        midi.Press(40, 127);
        h.Pump();
        Assert.True(h.Output.PullPeak(4096) > 0.05f);
        midi.Release(40);
        h.Pump();
        h.Output.PullPeak(Rate);
        Assert.Equal(0f, h.Output.PullPeak(4096));
    }

    [AvaloniaFact]
    public void Choosing_no_midi_keyboard_closes_the_device()
    {
        var midi = new FakeMidiKeyboard();
        var h = Setup(midi: midi);
        h.ViewModel.RefreshMidiDevices();
        h.ViewModel.SelectedMidiDevice = "Test Keys 49";

        h.ViewModel.SelectedMidiDevice = BadBox.App.ViewModels.MainViewModel.NoMidiDevice;

        Assert.Null(midi.OpenDevice);
    }
}
