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
