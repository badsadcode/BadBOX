using BadBox.Core;

namespace BadBox.Tests;

public class CoreTests
{
    [Theory]
    [InlineData(69, 440.0)]
    [InlineData(57, 220.0)]
    [InlineData(81, 880.0)]
    [InlineData(60, 261.6256)]
    public void Pitch_ToFrequency_uses_equal_temperament(int midi, double expected)
        => Assert.Equal(expected, Pitch.ToFrequency(midi), 3);

    [Theory]
    [InlineData(60, "C4", false)]
    [InlineData(61, "C#4", true)]
    [InlineData(69, "A4", false)]
    [InlineData(47, "B2", false)]
    public void Pitch_names_and_key_colours(int midi, string name, bool black)
    {
        Assert.Equal(name, Pitch.Name(midi));
        Assert.Equal(black, Pitch.IsBlackKey(midi));
    }

    [Fact]
    public void Pattern_FindAt_covers_whole_note_length()
    {
        var pattern = new Pattern();
        pattern.Add(new Note(60, 4, 3));

        Assert.Null(pattern.FindAt(60, 3));
        Assert.NotNull(pattern.FindAt(60, 4));
        Assert.NotNull(pattern.FindAt(60, 6));
        Assert.Null(pattern.FindAt(60, 7));
        Assert.Null(pattern.FindAt(61, 5));
    }

    [Fact]
    public void Song_survives_a_save_and_load_round_trip()
    {
        var original = DemoSong.Create();

        var json = SongSerializer.ToJson(original);
        var loaded = SongSerializer.FromJson(json);

        Assert.Equal(original.Name, loaded.Name);
        Assert.Equal(original.Tempo, loaded.Tempo);
        Assert.Equal(original.Channels.Count, loaded.Channels.Count);
        for (int c = 0; c < original.Channels.Count; c++)
        {
            var a = original.Channels[c];
            var b = loaded.Channels[c];
            Assert.Equal(a.Instrument.Waveform, b.Instrument.Waveform);
            Assert.Equal(a.Sequence, b.Sequence);
            Assert.Equal(a.Patterns.Count, b.Patterns.Count);
            for (int p = 0; p < a.Patterns.Count; p++)
                Assert.Equal(a.Patterns[p].Notes.ToArray(), b.Patterns[p].Notes.ToArray());
        }
        // Saving again gives byte-identical output: nothing is lost or reordered.
        Assert.Equal(json, SongSerializer.ToJson(loaded));
    }

    [Fact]
    public void Loading_fixes_sequences_that_do_not_match_bar_count()
    {
        var song = new Song { BarCount = 4, Channels = [new Channel { Sequence = [1, 2] }] };

        var loaded = SongSerializer.FromJson(SongSerializer.ToJson(song));

        Assert.Equal([1, 2, 0, 0], loaded.Channels[0].Sequence);
    }

    [Fact]
    public void Old_format_1_files_are_upgraded_to_ticks()
    {
        const string v1 = """
            {
              "formatVersion": 1, "name": "Old", "tempo": 100, "stepsPerBeat": 4, "beatsPerBar": 4, "barCount": 2,
              "channels": [ {
                "name": "Lead", "instrument": { "waveform": "pulse25", "volume": 0.5 },
                "patterns": [ { "notes": [ { "pitch": 60, "start": 2, "length": 3 } ] } ],
                "sequence": [ 1, 0 ]
              } ]
            }
            """;

        var song = SongSerializer.FromJson(v1);

        Assert.Equal(Song.CurrentFormatVersion, song.FormatVersion);
        Assert.Equal(new Note(60, 2 * 24, 3 * 24), song.Channels[0].Patterns[0].Notes[0]); // 24 ticks per sixteenth
        Assert.Equal(4, song.GridPerBeat);
        Assert.Equal((0, 2), (song.LoopStart, song.LoopLength));
        Assert.Equal(Waveform.Pulse25, song.Channels[0].Instrument.Waveform);
        Assert.Equal(0.8, song.Channels[0].Volume); // new in v2: default fader level
    }

    [Fact]
    public void Normalize_keeps_the_loop_inside_the_song()
    {
        var song = new Song { BarCount = 4, LoopStart = 10, LoopLength = 10 };

        song.Normalize();

        Assert.Equal(3, song.LoopStart);
        Assert.Equal(1, song.LoopLength);
    }

    [Fact]
    public void Channel_clone_is_a_deep_copy()
    {
        var original = DemoSong.Create().Channels[0];

        var copy = original.Clone();
        copy.Patterns[0].Add(new Note(100, 0, 1));
        copy.Instrument.Envelope.Attack = 9;
        copy.Sequence[0] = 99;

        Assert.NotEqual(original.Id, copy.Id);
        Assert.DoesNotContain(new Note(100, 0, 1), original.Patterns[0].Notes);
        Assert.NotEqual(9, original.Instrument.Envelope.Attack);
        Assert.NotEqual(99, original.Sequence[0]);
    }

    [Fact]
    public void Every_grid_choice_lands_on_whole_ticks()
    {
        Assert.All(Song.ValidGrids, grid => Assert.Equal(0, Song.TicksPerBeat % grid));
    }

    [Fact]
    public void Loading_a_song_from_the_future_fails_clearly()
    {
        var json = SongSerializer.ToJson(new Song { FormatVersion = Song.CurrentFormatVersion + 1 });

        var error = Assert.Throws<InvalidDataException>(() => SongSerializer.FromJson(json));
        Assert.Contains("newer version", error.Message);
    }
}
