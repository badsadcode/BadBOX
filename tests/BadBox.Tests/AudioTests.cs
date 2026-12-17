using BadBox.Audio;
using BadBox.Core;

namespace BadBox.Tests;

public class AudioTests
{
    private const int Rate = 44100;

    /// <summary>A song with a single channel holding one note for the whole first bar.</summary>
    private static Song OneNote(Waveform waveform, int pitch = 69)
    {
        var pattern = new Pattern();
        pattern.Add(new Note(pitch, 0, 16));
        var song = new Song
        {
            Tempo = 60, // 16 steps at 60 bpm, 4 steps per beat = 4 seconds
            BarCount = 1,
            Channels =
            [
                new Channel
                {
                    Instrument = new Instrument
                    {
                        Waveform = waveform,
                        Envelope = new Envelope { Attack = 0.001, Decay = 0.001, Sustain = 1, Release = 0.01 },
                    },
                    Patterns = [pattern],
                    Sequence = [1],
                },
            ],
        };
        song.Normalize();
        return song;
    }

    /// <summary>Estimates frequency by counting upward zero crossings over a stretch of audio.</summary>
    private static double MeasureFrequency(float[] samples, int from, int count)
    {
        int crossings = 0;
        for (int i = from + 1; i < from + count; i++)
        {
            if (samples[i - 1] < 0 && samples[i] >= 0)
                crossings++;
        }
        return crossings / (count / (double)Rate);
    }

    [Theory]
    [InlineData(Waveform.Square)]
    [InlineData(Waveform.Pulse25)]
    [InlineData(Waveform.Triangle)]
    [InlineData(Waveform.Saw)]
    [InlineData(Waveform.Sine)]
    public void A4_note_plays_at_440_hz(Waveform waveform)
    {
        var samples = SongRenderer.Render(OneNote(waveform), Rate);

        double measured = MeasureFrequency(samples, Rate / 2, Rate * 2);

        Assert.InRange(measured, 438, 442);
    }

    [Fact]
    public void Render_length_matches_song_plus_short_tail()
    {
        var song = OneNote(Waveform.Square);

        var samples = SongRenderer.Render(song, Rate);

        double seconds = samples.Length / (double)Rate;
        Assert.InRange(seconds, 4.0, 4.2);
    }

    [Fact]
    public void Output_never_exceeds_full_scale_even_when_overloaded()
    {
        var song = DemoSong.Create();
        foreach (var channel in song.Channels)
            channel.Instrument.Volume = 1.0;

        var samples = SongRenderer.Render(song, Rate);

        Assert.All(samples, s => Assert.InRange(s, -1f, 1f));
        Assert.Contains(samples, s => Math.Abs(s) > 0.3f); // ...and it's not silent.
    }

    [Fact]
    public void Muted_channel_is_silent()
    {
        var song = OneNote(Waveform.Square);
        song.Channels[0].Muted = true;

        var samples = SongRenderer.Render(song, Rate);

        Assert.All(samples, s => Assert.Equal(0f, s));
    }

    [Fact]
    public void Noise_is_noisy_and_not_stuck()
    {
        var samples = SongRenderer.Render(OneNote(Waveform.Noise, 72), Rate);

        var middle = samples.AsSpan(Rate, Rate);
        int positive = 0;
        foreach (var s in middle)
            if (s > 0) positive++;
        // Roughly balanced between positive and negative, unlike a stuck or DC signal.
        Assert.InRange(positive, Rate * 0.35, Rate * 0.65);
    }

    [Fact]
    public void Note_is_released_after_its_length()
    {
        var song = OneNote(Waveform.Square);

        var samples = SongRenderer.Render(song, Rate);

        // Note lasts 4 s, release is 10 ms, so 4.05 s onward must be silent.
        int silentFrom = (int)(4.05 * Rate);
        for (int i = silentFrom; i < samples.Length; i++)
            Assert.Equal(0f, samples[i]);
    }

    [Fact]
    public void Wav_file_has_valid_header_and_size()
    {
        float[] samples = [0f, 0.5f, -0.5f, 1f];
        using var stream = new MemoryStream();

        WavWriter.Write(stream, samples, Rate);

        var bytes = stream.ToArray();
        Assert.Equal(44 + samples.Length * 2, bytes.Length);
        Assert.Equal("RIFF"u8.ToArray(), bytes[..4]);
        Assert.Equal("WAVE"u8.ToArray(), bytes[8..12]);
        Assert.Equal(Rate, BitConverter.ToInt32(bytes, 24));
        Assert.Equal(short.MaxValue, BitConverter.ToInt16(bytes, 44 + 6));
    }

    [Fact]
    public void Looping_sequencer_wraps_back_to_step_zero()
    {
        var song = OneNote(Waveform.Square);
        song.Tempo = 999;
        var sequencer = new Sequencer(song, Rate);
        var buffer = new float[64 * 700]; // ~1 s, far longer than 16 steps at 999 bpm

        int maxStep = 0;
        bool wrapped = false;
        for (int i = 0; i < buffer.Length; i += 64)
        {
            sequencer.Read(buffer.AsSpan(i, 64));
            if (sequencer.CurrentStep < maxStep) wrapped = true;
            maxStep = Math.Max(maxStep, sequencer.CurrentStep);
        }

        Assert.True(wrapped);
        Assert.Equal(15, maxStep);
    }
}
