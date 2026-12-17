using Avalonia.Headless.XUnit;
using BadBox.App.ViewModels;
using BadBox.Audio.Transcription;
using BadBox.Core;

namespace BadBox.App.Tests;

public class HumTests
{
    /// <summary>A simple sung melody: harmonic tones with small gaps, as a recording would arrive.</summary>
    internal static MonoAudio Sing(double centsSharp, params (int Pitch, double Start, double Duration)[] notes)
    {
        const int rate = 44100;
        double total = notes.Max(n => n.Start + n.Duration) + 0.3;
        var samples = new float[(int)(total * rate)];
        double phase = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            double t = (double)i / rate;
            foreach (var (pitch, start, duration) in notes)
            {
                if (t < start || t >= start + duration)
                    continue;
                phase += 440 * Math.Pow(2, (pitch - 69 + centsSharp / 100) / 12) / rate;
                double envelope = Math.Min(1, Math.Min((t - start) / 0.02, (start + duration - t) / 0.03));
                samples[i] = (float)(0.3 * envelope * (Math.Sin(2 * Math.PI * phase) + 0.5 * Math.Sin(4 * Math.PI * phase)));
            }
        }
        return new MonoAudio(samples, rate);
    }

    private static Note[] Bar(Harness h, int channel, int bar) => h.ViewModel.Song.Channels[channel].PatternAt(bar)?.Notes.ToArray() ?? [];

    [AvaloniaFact]
    public void Seconds_become_ticks_at_the_song_tempo_from_the_cursor()
    {
        var h = new Harness();
        h.ViewModel.Tempo = 120; // one beat = 0.5 s = 96 ticks
        h.ViewModel.History.Clear();
        var harmony = h.ViewModel.Song.Channels[1];
        FoundNote[] notes = [new(0.0, 0.24, 60, 60, 1), new(0.51, 0.26, 62, 62, 0.7), new(1.98, 0.5, 64, 64, 1)];

        int inserted = h.ViewModel.InsertHummedNotes(harmony, notes, startTick: 2 * 384, quantize: true); // bar 3

        Assert.Equal(3, inserted);
        // A sixteenth grid: 24 ticks. 0.51 s → 98 ticks → 96; 0.26 s → 50 → 48. 1.98 s → 380 → 384: the next bar.
        Assert.Equal([new Note(60, 0, 48), new Note(62, 96, 48, 0.7)], Bar(h, 1, 2));
        Assert.Equal([new Note(64, 0, 96)], Bar(h, 1, 3));
        Assert.Equal(3, h.ViewModel.Roll.SelectionCount + (h.ViewModel.Roll.FirstBar == 2 ? 0 : 0)); // all selected

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Empty(Bar(h, 1, 2));
        Assert.Empty(Bar(h, 1, 3));
        Assert.False(h.ViewModel.History.CanUndo);
    }

    [AvaloniaFact]
    public void Notes_past_the_end_of_the_song_are_left_out_and_reported()
    {
        var h = new Harness();
        h.ViewModel.Tempo = 120;
        FoundNote[] notes = [new(0, 0.25, 60, 60, 1), new(30, 0.25, 62, 62, 1)]; // 30 s is far past 8 bars

        int inserted = h.ViewModel.InsertHummedNotes(h.ViewModel.Song.Channels[1], notes, 7 * 384, quantize: true);

        Assert.Equal(1, inserted);
        Assert.Contains("didn't fit", h.ViewModel.StatusText);
    }

    [AvaloniaFact]
    public async Task The_window_finds_notes_corrects_tuning_and_reacts_to_options_instantly()
    {
        var song = SongTemplates.Empty();
        song.Key = 0;
        song.Scale = ScaleType.Minor; // C minor: no E natural
        var hum = new HumViewModel(null, song, "Lead, from bar 1");
        Assert.True(hum.SnapToScale); // on by default when the song has a scale

        await hum.AnalyseAsync(Sing(30, (60, 0.1, 0.3), (63, 0.5, 0.3), (67, 0.9, 0.3), (64, 1.3, 0.3)), "a test");

        Assert.Equal([60, 63, 67, 63], hum.Result!.Notes.Select(n => n.Pitch)); // E (64) isn't in C minor: nearest is Eb
        Assert.Contains("30 cents sharp", hum.Status);

        hum.SnapToScale = false;
        Assert.Equal([60, 63, 67, 64], hum.Result!.Notes.Select(n => n.Pitch));
        Assert.True(hum.HasNotes);
    }

    [AvaloniaFact]
    public async Task Silence_finds_nothing_and_says_how_to_do_better()
    {
        var hum = new HumViewModel(null, SongTemplates.Empty(), "Lead");

        await hum.AnalyseAsync(new MonoAudio(new float[44100], 44100), "silence");

        Assert.False(hum.HasNotes);
        Assert.Contains("No notes found", hum.Status);
    }

    [AvaloniaFact]
    public async Task Hum_command_inserts_at_the_cursor_into_the_selected_channel()
    {
        var dialogs = new FakeDialogs
        {
            HumWindow = async hum =>
            {
                await hum.AnalyseAsync(Sing(0, (60, 0.0, 0.25), (64, 0.5, 0.25)), "a test");
                return true; // "Insert notes"
            },
        };
        var h = new Harness(dialogs);
        h.ViewModel.Tempo = 120;
        h.ViewModel.SelectCell(h.Cell(1, 2));                    // Harmony, bar 3 (empty in the demo)
        h.ViewModel.Roll.SetCursor(0);                           // the start of bar 3

        await h.ViewModel.HumToNotesCommand.ExecuteAsync(null);

        Assert.Equal([(60, 0), (64, 96)], Bar(h, 1, 2).OrderBy(n => n.Start).Select(n => (n.Pitch, n.Start)));
    }

    [AvaloniaFact]
    public async Task Cancelling_the_window_inserts_nothing()
    {
        var dialogs = new FakeDialogs
        {
            HumWindow = async hum =>
            {
                await hum.AnalyseAsync(Sing(0, (60, 0.0, 0.3)), "a test");
                return false;
            },
        };
        var h = new Harness(dialogs);

        await h.ViewModel.HumToNotesCommand.ExecuteAsync(null);

        Assert.False(h.ViewModel.History.CanUndo);
    }
}

/// <summary>A microphone that "hears" a prepared recording.</summary>
public sealed class FakeMicrophone(MonoAudio recording, bool works = true) : IMicrophone
{
    public bool IsRecording { get; private set; }
    public float Level => IsRecording ? 0.3f : 0;
    public double Seconds => IsRecording ? 1.5 : 0;
    public int Starts { get; private set; }

    public bool Start(out string error)
    {
        error = works ? "" : "No microphone found.";
        if (!works)
            return false;
        Starts++;
        IsRecording = true;
        return true;
    }

    public MonoAudio Stop()
    {
        IsRecording = false;
        return recording;
    }

    public void Dispose() { }
}

public class HumMicrophoneTests
{
    private static Note[] Bar(Harness h, int channel, int bar) => h.ViewModel.Song.Channels[channel].PatternAt(bar)?.Notes.ToArray() ?? [];

    [AvaloniaFact]
    public async Task Humming_along_with_the_song_fits_its_bars_with_latency_taken_off()
    {
        // The singer hums C4 heard at beat 2 of the loop: with 100 ms speaker lag (+20 ms mic), it's recorded at 0.62 s.
        var microphone = new FakeMicrophone(HumTests.Sing(0, (60, 0.62, 0.25), (64, 1.12, 0.25)));
        bool songWasPlaying = false;
        var dialogs = new FakeDialogs
        {
            HumWindow = async hum =>
            {
                Assert.True(hum.PlaySongWhileHumming);
                hum.StartRecording();
                Assert.True(hum.IsRecording);
                Assert.Contains("where the song started", hum.Target);
                songWasPlaying = true;
                await hum.StopRecordingAsync();
                return true;
            },
        };
        var h = new Harness(dialogs, microphone: microphone, latencySeconds: 0.1);
        h.ViewModel.CountIn = false;
        h.ViewModel.Tempo = 120;
        h.ViewModel.SetLoop(2, 3);               // the song (and the humming) starts at bar 3
        h.ViewModel.SelectCell(h.Cell(1, 2));    // Harmony bar 3: empty
        h.ViewModel.Roll.SetCursor(200);         // ignored when humming along

        await h.ViewModel.HumToNotesCommand.ExecuteAsync(null);

        Assert.True(songWasPlaying);
        Assert.False(h.ViewModel.IsPlaying);     // stopped with the recording
        Assert.Equal([(60, 96), (64, 192)], Bar(h, 1, 2).OrderBy(n => n.Start).Select(n => (n.Pitch, n.Start)));
    }

    [AvaloniaFact]
    public async Task Humming_without_the_song_starts_at_the_cursor()
    {
        var microphone = new FakeMicrophone(HumTests.Sing(0, (60, 0.0, 0.25)));
        var dialogs = new FakeDialogs
        {
            HumWindow = async hum =>
            {
                hum.PlaySongWhileHumming = false;
                hum.StartRecording();
                await hum.StopRecordingAsync();
                return true;
            },
        };
        var h = new Harness(dialogs, microphone: microphone, latencySeconds: 0.1);
        h.ViewModel.SelectCell(h.Cell(1, 1));    // Harmony bar 2: empty
        h.ViewModel.Roll.SetCursor(96);

        await h.ViewModel.HumToNotesCommand.ExecuteAsync(null);

        Assert.False(h.ViewModel.IsPlaying);
        Assert.Equal([(60, 96)], Bar(h, 1, 1).Select(n => (n.Pitch, n.Start)));
    }

    [AvaloniaFact]
    public void No_microphone_says_so_in_the_window()
    {
        var hum = new HumViewModel(null, SongTemplates.Empty(), "Lead", microphone: new FakeMicrophone(new MonoAudio([], 44100), works: false));

        hum.StartRecording();

        Assert.False(hum.IsRecording);
        Assert.Contains("No microphone", hum.Status);
    }

    [AvaloniaFact]
    public async Task Closing_the_window_while_recording_stops_everything()
    {
        var microphone = new FakeMicrophone(HumTests.Sing(0, (60, 0.0, 0.25)));
        var dialogs = new FakeDialogs
        {
            HumWindow = hum =>
            {
                hum.StartRecording();
                return Task.FromResult(false); // window closed mid-recording
            },
        };
        var h = new Harness(dialogs, microphone: microphone);

        await h.ViewModel.HumToNotesCommand.ExecuteAsync(null);

        Assert.False(microphone.IsRecording);
        Assert.False(h.ViewModel.IsPlaying);
        Assert.False(h.ViewModel.History.CanUndo);
    }
}

public class HumCountInTests
{
    [AvaloniaFact]
    public async Task Humming_along_after_a_count_in_still_lands_on_the_beat()
    {
        // At 120 BPM the count-in bar lasts 2 s; with 100 ms speaker lag + 20 ms mic, beat 2 of the song is at 2.62 s.
        var microphone = new FakeMicrophone(HumTests.Sing(0, (60, 2.62, 0.25)));
        var dialogs = new FakeDialogs
        {
            HumWindow = async hum =>
            {
                hum.StartRecording();
                Assert.Contains("Count-in", hum.Status);
                await hum.StopRecordingAsync();
                return true;
            },
        };
        var h = new Harness(dialogs, microphone: microphone, latencySeconds: 0.1);
        h.ViewModel.Tempo = 120;
        h.ViewModel.SetLoop(2, 3);
        h.ViewModel.SelectCell(h.Cell(1, 2));
        Assert.True(h.ViewModel.CountIn); // on by default

        await h.ViewModel.HumToNotesCommand.ExecuteAsync(null);

        Assert.Equal([(60, 96)], h.ViewModel.Song.Channels[1].PatternAt(2)!.Notes.Select(n => (n.Pitch, n.Start)));
    }
}
