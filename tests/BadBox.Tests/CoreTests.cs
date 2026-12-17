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
    public void Loading_a_song_from_the_future_fails_clearly()
    {
        var json = SongSerializer.ToJson(new Song { FormatVersion = Song.CurrentFormatVersion + 1 });

        var error = Assert.Throws<InvalidDataException>(() => SongSerializer.FromJson(json));
        Assert.Contains("newer version", error.Message);
    }
}
