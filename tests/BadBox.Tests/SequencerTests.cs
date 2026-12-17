using BadBox.Audio;
using BadBox.Core;

namespace BadBox.Tests;

public class SequencerTests
{
    private const int Rate = 44100;

    private static Song Bars(int count)
    {
        var song = AudioTests.OneNote(Waveform.Square);
        song.Tempo = 999;
        song.BarCount = count;
        song.LoopLength = count;
        song.Normalize();
        return song;
    }

    /// <summary>Plays for a while and records every bar the sequencer passed through, in order.</summary>
    private static List<int> BarsVisited(Sequencer sequencer, int blocks = 3000)
    {
        var buffer = new float[128];
        var bars = new List<int>();
        for (int i = 0; i < blocks; i++)
        {
            sequencer.Read(buffer);
            int bar = sequencer.CurrentTick / sequencer.TicksPerBar;
            if (sequencer.CurrentTick >= 0 && (bars.Count == 0 || bars[^1] != bar))
                bars.Add(bar);
        }
        return bars;
    }

    [Fact]
    public void Playback_repeats_the_loop_region_only()
    {
        var song = Bars(8);
        song.LoopStart = 2;
        song.LoopLength = 3; // bars 2, 3, 4

        var visited = BarsVisited(new Sequencer(SongSnapshot.From(song), Rate));

        Assert.Equal([2, 3, 4, 2, 3, 4], visited.Take(6));
        Assert.All(visited, bar => Assert.InRange(bar, 2, 4));
    }

    [Fact]
    public void Shrinking_the_song_while_playing_jumps_back_into_range()
    {
        var song = Bars(8);
        var sequencer = new Sequencer(SongSnapshot.From(song), Rate);
        var buffer = new float[128];
        while (sequencer.CurrentTick / sequencer.TicksPerBar < 6)
            sequencer.Read(buffer);

        song.BarCount = 2;
        song.Normalize();
        sequencer.Update(SongSnapshot.From(song));
        var visited = BarsVisited(sequencer, 50);

        Assert.All(visited.Skip(1), bar => Assert.InRange(bar, 0, 1));
    }

    [Fact]
    public void Removing_a_channel_keeps_the_other_channels_notes_ringing()
    {
        var song = AudioTests.OneNote(Waveform.Square);
        var second = song.Channels[0].Clone();
        song.Channels.Insert(0, second); // removing this one shifts the original channel's index
        var sequencer = new Sequencer(SongSnapshot.From(song), Rate);
        var buffer = new float[4096];
        sequencer.Read(buffer);

        song.Channels.Remove(second);
        sequencer.Update(SongSnapshot.From(song));
        sequencer.Read(buffer);

        Assert.True(AudioTests.Peak(buffer) > 0.1f);
    }

    [Fact]
    public void Edits_on_one_thread_while_audio_runs_on_another_never_crash()
    {
        // The UI thread keeps restructuring the song and handing snapshots over while the audio thread plays.
        var song = DemoSong.Create();
        var sequencer = new Sequencer(SongSnapshot.From(song), Rate);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        Exception? audioError = null;

        var audio = new Thread(() =>
        {
            var buffer = new float[256];
            try
            {
                while (!stop.IsCancellationRequested)
                    sequencer.Read(buffer);
            }
            catch (Exception ex)
            {
                audioError = ex;
            }
        });
        audio.Start();

        var random = new Random(42);
        while (!stop.IsCancellationRequested)
        {
            switch (random.Next(5))
            {
                case 0 when song.Channels.Count < 12:
                    song.Channels.Insert(random.Next(song.Channels.Count + 1), song.Channels[random.Next(song.Channels.Count)].Clone());
                    break;
                case 1 when song.Channels.Count > 1:
                    song.Channels.RemoveAt(random.Next(song.Channels.Count));
                    break;
                case 2:
                    song.BarCount = random.Next(1, 16);
                    song.LoopStart = random.Next(song.BarCount);
                    song.LoopLength = 99;
                    break;
                case 3:
                    song.BeatsPerBar = random.Next(1, 8);
                    song.Tempo = random.Next(60, 999);
                    break;
                default:
                    var channel = song.Channels[random.Next(song.Channels.Count)];
                    channel.Patterns.Add(new Pattern { Notes = [new Note(60, random.Next(384), 24)] });
                    channel.Pan = random.NextDouble() * 2 - 1;
                    break;
            }
            song.Normalize();
            sequencer.Update(SongSnapshot.From(song));
        }
        audio.Join();

        Assert.Null(audioError);
    }
}

public class MetronomeTests
{
    private const int Rate = 44100;

    /// <summary>A song with nothing audible: only the metronome can make sound.</summary>
    private static SongSnapshot Silent()
    {
        var song = DemoSong.Create();
        song.Tempo = 120;
        foreach (var channel in song.Channels)
            channel.Muted = true;
        return SongSnapshot.From(song);
    }

    private static float[] Left(Sequencer sequencer, double seconds)
    {
        var stereo = new float[(int)(seconds * Rate) * 2];
        for (int at = 0; at < stereo.Length; at += 512)
            sequencer.Read(stereo.AsSpan(at, Math.Min(512, stereo.Length - at)));
        return AudioTests.Left(stereo);
    }

    [Fact]
    public void Clicks_land_on_every_beat_with_a_higher_one_on_the_downbeat()
    {
        var left = Left(new Sequencer(Silent(), Rate) { Metronome = true }, 2.0); // one bar at 120 BPM

        for (int beat = 0; beat < 4; beat++)
        {
            int at = (int)(beat * 0.5 * Rate);
            Assert.True(AudioTests.Peak(left.AsSpan(at, Rate / 50)) > 0.05f, $"no click on beat {beat + 1}");
            Assert.True(AudioTests.Peak(left.AsSpan(at + Rate / 10, Rate / 4)) < 0.001f, $"click on beat {beat + 1} rings too long");
        }
        // The downbeat click is pitched higher: more zero crossings in its first 20 ms.
        int Crossings(int at) => Enumerable.Range(at + 1, Rate / 50).Count(i => left[i - 1] < 0 && left[i] >= 0);
        Assert.True(Crossings(0) > 1.5 * Crossings(Rate / 2));
    }

    [Fact]
    public void Count_in_clicks_a_bar_before_the_song_starts()
    {
        var song = DemoSong.Create();
        song.Tempo = 120;
        var sequencer = new Sequencer(SongSnapshot.From(song), Rate, countInBars: 1);
        var block = new float[1024];

        sequencer.Read(block);
        Assert.True(sequencer.IsCountingIn);
        Assert.Equal(-1, sequencer.CurrentTick);          // the playhead waits

        var left = Left(sequencer, 2.5);
        Assert.False(sequencer.IsCountingIn);
        Assert.True(sequencer.CurrentTick > 0);
        // During the count-in only clicks: silence between them; the song itself starts at 2 s.
        Assert.True(AudioTests.Peak(left.AsSpan((int)(0.2 * Rate), Rate / 5)) < 0.001f);
        Assert.True(AudioTests.Peak(left.AsSpan((int)(2.05 * Rate), Rate / 10)) > 0.05f);
    }

    [Fact]
    public void Off_by_default_so_exports_never_contain_clicks()
    {
        var left = Left(new Sequencer(Silent(), Rate), 2.0);

        Assert.Equal(0f, AudioTests.Peak(left));
    }
}
