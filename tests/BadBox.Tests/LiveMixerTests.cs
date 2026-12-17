using BadBox.Audio;
using BadBox.Core;

namespace BadBox.Tests;

public class LiveMixerTests
{
    private const int Rate = 44100;

    private static Instrument Square(double release = 0.01, double volume = 0.8) =>
        new() { Volume = volume, Envelope = new Envelope { Release = release } };

    [Fact]
    public void Silent_when_nothing_is_playing()
    {
        var mixer = new LiveMixer(Rate);
        var buffer = new float[512];
        Array.Fill(buffer, 0.5f); // garbage that must be overwritten

        mixer.Read(buffer);

        Assert.All(buffer, s => Assert.Equal(0f, s));
    }

    [Fact]
    public void Preview_sounds_and_then_stops()
    {
        var mixer = new LiveMixer(Rate);
        var buffer = new float[Rate]; // half a second of stereo

        mixer.Preview(Square(), 69, seconds: 0.1);
        mixer.Read(buffer);

        Assert.True(AudioTests.Peak(buffer.AsSpan(0, Rate / 10)) > 0.1f);  // audible at the start
        Assert.Equal(0f, AudioTests.Peak(buffer.AsSpan(Rate / 2)));        // gone after 0.1 s + release
    }

    [Fact]
    public void Preview_follows_the_channel_pan()
    {
        var mixer = new LiveMixer(Rate);
        var buffer = new float[8192];

        mixer.Preview(Square(), 69, seconds: 0.5, pan: 1f);
        mixer.Read(buffer);

        Assert.Equal(0f, AudioTests.Peak(AudioTests.Left(buffer)));
        Assert.True(AudioTests.Peak(AudioTests.Right(buffer)) > 0.1f);
    }

    [Fact]
    public void Preview_mixes_on_top_of_the_song_without_exceeding_full_scale()
    {
        var song = DemoSong.Create();
        foreach (var channel in song.Channels)
            channel.Instrument.Volume = 1.0;
        var mixer = new LiveMixer(Rate) { Sequencer = new Sequencer(SongSnapshot.From(song), Rate), MasterVolume = 1 };
        var buffer = new float[Rate * 2];

        for (int i = 0; i < 16; i++)
            mixer.Preview(Square(volume: 1), 60 + i, seconds: 1, volume: 1);
        mixer.Read(buffer);

        Assert.All(buffer, s => Assert.InRange(s, -1f, 1f));
    }

    [Fact]
    public void Previews_are_heard_through_the_instruments_effects()
    {
        var instrument = Square();
        instrument.Effects.Reverb = new ReverbSettings { Enabled = true, Size = 0.8, Mix = 0.5 };
        var mixer = new LiveMixer(Rate);
        var buffer = new float[Rate]; // 0.5 s stereo

        mixer.Preview(instrument, 69, seconds: 0.05);
        mixer.Read(buffer);

        // The note is over after ~0.06 s; reverb keeps sounding well after that.
        Assert.True(AudioTests.Peak(buffer.AsSpan(Rate / 2)) > 0.001f);
    }

    [Fact]
    public void Stopping_the_song_leaves_previews_working()
    {
        var mixer = new LiveMixer(Rate) { Sequencer = new Sequencer(SongSnapshot.From(DemoSong.Create()), Rate) };
        var buffer = new float[4096];
        mixer.Read(buffer);

        mixer.Sequencer = null;
        mixer.Preview(Square(), 72, seconds: 0.2);
        mixer.Read(buffer);

        Assert.True(AudioTests.Peak(buffer) > 0.1f);
    }
}
