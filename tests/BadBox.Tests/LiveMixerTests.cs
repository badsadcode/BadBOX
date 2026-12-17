using BadBox.Audio;
using BadBox.Core;

namespace BadBox.Tests;

public class LiveMixerTests
{
    private const int Rate = 44100;

    private static float Peak(ReadOnlySpan<float> samples)
    {
        float peak = 0;
        foreach (var s in samples)
            peak = Math.Max(peak, Math.Abs(s));
        return peak;
    }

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
        var instrument = new Instrument { Envelope = new Envelope { Release = 0.01 } };
        var buffer = new float[Rate / 2];

        mixer.Preview(instrument, 69, seconds: 0.1);
        mixer.Read(buffer);

        Assert.True(Peak(buffer.AsSpan(0, Rate / 20)) > 0.1f);     // audible at the start
        Assert.Equal(0f, Peak(buffer.AsSpan(Rate / 4)));            // gone after 0.1 s + release
    }

    [Fact]
    public void Preview_mixes_on_top_of_the_song_without_exceeding_full_scale()
    {
        var song = DemoSong.Create();
        foreach (var channel in song.Channels)
            channel.Instrument.Volume = 1.0;
        var mixer = new LiveMixer(Rate) { Sequencer = new Sequencer(song, Rate) };
        var loud = new Instrument { Volume = 1.0 };
        var buffer = new float[Rate];

        for (int i = 0; i < 16; i++)
            mixer.Preview(loud, 60 + i, seconds: 1);
        mixer.Read(buffer);

        Assert.All(buffer, s => Assert.InRange(s, -1f, 1f));
    }

    [Fact]
    public void Stopping_the_song_leaves_previews_working()
    {
        var mixer = new LiveMixer(Rate) { Sequencer = new Sequencer(DemoSong.Create(), Rate) };
        var buffer = new float[2048];
        mixer.Read(buffer);

        mixer.Sequencer = null;
        mixer.Preview(new Instrument(), 72, seconds: 0.2);
        mixer.Read(buffer);

        Assert.True(Peak(buffer) > 0.1f);
    }
}
