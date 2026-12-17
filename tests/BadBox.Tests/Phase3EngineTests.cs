using BadBox.Audio;
using BadBox.Core;

namespace BadBox.Tests;

public class Phase3EngineTests
{
    private const int Rate = 44100;

    [Fact]
    public void Velocity_scales_the_note_volume()
    {
        float PeakAt(double velocity)
        {
            var song = AudioTests.OneNote(Waveform.Square);
            var note = song.Channels[0].Patterns[0].Notes[0];
            song.Channels[0].Patterns[0].Notes = [note with { Velocity = velocity }];
            song.MasterVolume = 0.3; // stay well under the limiter
            return AudioTests.Peak(SongRenderer.Render(song, Rate));
        }

        Assert.InRange(PeakAt(0.5) / PeakAt(1.0), 0.48, 0.52);
    }

    [Fact]
    public void Old_notes_without_velocity_load_at_full_velocity()
    {
        const string v3 = """
            { "formatVersion": 3, "barCount": 1, "channels": [ { "patterns": [ { "notes": [ { "pitch": 60, "start": 0, "length": 24 } ] } ],
              "sequence": [1] } ] }
            """;

        var note = SongSerializer.FromJson(v3).Channels[0].Patterns[0].Notes[0];

        Assert.Equal(1.0, note.Velocity);
    }

    [Fact]
    public void Key_and_scale_survive_save_and_load()
    {
        var song = new Song { Key = 9, Scale = ScaleType.MinorPentatonic };

        var loaded = SongSerializer.FromJson(SongSerializer.ToJson(song));

        Assert.Equal((9, ScaleType.MinorPentatonic), (loaded.Key, loaded.Scale));
    }

    [Theory]
    [InlineData(ScaleType.Major, 0, new[] { 60, 62, 64, 65, 67, 69, 71, 72 })]
    [InlineData(ScaleType.Minor, 9, new[] { 57, 59, 60, 62, 64, 65, 67, 69 })]
    [InlineData(ScaleType.MinorPentatonic, 4, new[] { 52, 55, 57, 59, 62, 64 })]
    public void Scales_contain_the_right_notes(ScaleType scale, int key, int[] expectedFromOneOctave)
    {
        int low = expectedFromOneOctave[0];
        var inScale = Enumerable.Range(low, 13).Where(p => Scales.Contains(scale, key, p));

        Assert.Equal(expectedFromOneOctave, inScale.Take(expectedFromOneOctave.Length));
        Assert.All(Enum.GetValues<ScaleType>(), s => Assert.True(Scales.Contains(s, key, key + 48))); // root always in
    }

    [Fact]
    public void Held_note_sounds_until_released_then_fades()
    {
        var mixer = new LiveMixer(Rate);
        var instrument = new Instrument { Envelope = new Envelope { Sustain = 1, Release = 0.02 } };
        var buffer = new float[Rate]; // 0.5 s stereo

        mixer.HoldNote(key: 7, instrument, 69);
        mixer.Read(buffer);
        mixer.Read(buffer);
        Assert.True(AudioTests.Peak(buffer.AsSpan(buffer.Length - 2000)) > 0.1f); // still sounding after 1 s

        mixer.ReleaseNote(7);
        mixer.Read(buffer);
        Assert.Equal(0f, AudioTests.Peak(buffer.AsSpan(Rate / 2)));             // gone 0.25 s after release
    }

    [Fact]
    public void Holding_the_same_key_again_replaces_the_old_note()
    {
        var mixer = new LiveMixer(Rate);
        var instrument = new Instrument { Envelope = new Envelope { Sustain = 1, Release = 0.01 } };
        var buffer = new float[Rate];

        mixer.HoldNote(1, instrument, 60);
        mixer.HoldNote(1, instrument, 72); // e.g. a key-repeat that slipped through
        mixer.Read(buffer);
        mixer.ReleaseNote(1);
        mixer.Read(buffer);

        Assert.Equal(0f, AudioTests.Peak(buffer.AsSpan(Rate / 2))); // nothing left stuck
    }
}

public class NoteJsonTests
{
    [Fact]
    public void Velocity_is_saved_only_when_not_full()
    {
        var song = new Song { BarCount = 1, Channels = [new Channel { Sequence = [1],
            Patterns = [new Pattern { Notes = [new Note(60, 0, 24), new Note(62, 24, 24, 0.25)] }] }] };

        string json = SongSerializer.ToJson(song);
        var notes = SongSerializer.FromJson(json).Channels[0].Patterns[0].Notes;

        Assert.Equal([new Note(60, 0, 24), new Note(62, 24, 24, 0.25)], notes.ToArray());
        Assert.Equal(1, json.Split("velocity").Length - 1);
    }
}
