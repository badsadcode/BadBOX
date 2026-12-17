using BadBox.Audio;
using BadBox.Core;

namespace BadBox.Tests;

public class AudioTests
{
    private const int Rate = 44100;
    private const int Beat = Song.TicksPerBeat;

    /// <summary>A song with a single channel holding one note for the whole first bar (4 s at 60 bpm).</summary>
    internal static Song OneNote(Waveform waveform, int pitch = 69)
    {
        var pattern = new Pattern();
        pattern.Add(new Note(pitch, 0, 4 * Beat));
        var song = new Song
        {
            Tempo = 60,
            BarCount = 1,
            LoopLength = 1,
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

    internal static float[] Left(float[] stereo) => [.. stereo.Where((_, i) => i % 2 == 0)];
    internal static float[] Right(float[] stereo) => [.. stereo.Where((_, i) => i % 2 == 1)];

    /// <summary>Estimates frequency by counting upward zero crossings over a stretch of audio.</summary>
    internal static double MeasureFrequency(float[] mono, int from, int count)
    {
        int crossings = 0;
        for (int i = from + 1; i < from + count; i++)
        {
            if (mono[i - 1] < 0 && mono[i] >= 0)
                crossings++;
        }
        return crossings / (count / (double)Rate);
    }

    internal static float Peak(ReadOnlySpan<float> samples)
    {
        float peak = 0;
        foreach (var s in samples)
            peak = Math.Max(peak, Math.Abs(s));
        return peak;
    }

    [Theory]
    [InlineData(Waveform.Square)]
    [InlineData(Waveform.Pulse25)]
    [InlineData(Waveform.Triangle)]
    [InlineData(Waveform.Saw)]
    [InlineData(Waveform.Sine)]
    public void A4_note_plays_at_440_hz(Waveform waveform)
    {
        var left = Left(SongRenderer.Render(OneNote(waveform), Rate));

        Assert.InRange(MeasureFrequency(left, Rate / 2, Rate * 2), 438, 442);
    }

    [Fact]
    public void Detune_shifts_the_pitch_by_cents()
    {
        var song = OneNote(Waveform.Sine);
        song.Channels[0].Instrument.Detune = 100; // one semitone up: A#4

        var left = Left(SongRenderer.Render(song, Rate));

        Assert.InRange(MeasureFrequency(left, Rate / 2, Rate * 2), 464, 468); // 466.16 Hz
    }

    [Fact]
    public void Render_length_matches_song_plus_short_tail()
    {
        var samples = SongRenderer.Render(OneNote(Waveform.Square), Rate);

        double seconds = samples.Length / 2.0 / Rate;
        Assert.InRange(seconds, 4.0, 4.2);
    }

    [Fact]
    public void Centred_channel_is_equal_on_both_sides()
    {
        var samples = SongRenderer.Render(OneNote(Waveform.Square), Rate);

        Assert.Equal(Left(samples), Right(samples));
    }

    [Theory]
    [InlineData(-1.0, true)]
    [InlineData(1.0, false)]
    public void Hard_pan_puts_sound_on_one_side_only(double pan, bool expectLeft)
    {
        var song = OneNote(Waveform.Square);
        song.Channels[0].Pan = pan;

        var samples = SongRenderer.Render(song, Rate);

        float left = Peak(Left(samples)), right = Peak(Right(samples));
        Assert.True(expectLeft ? left > 0.1f && right < 1e-6f : right > 0.1f && left < 1e-6f);
    }

    [Fact]
    public void Channel_volume_zero_is_silent()
    {
        var song = OneNote(Waveform.Square);
        song.Channels[0].Volume = 0;

        Assert.Equal(0f, Peak(SongRenderer.Render(song, Rate)));
    }

    [Fact]
    public void Solo_silences_the_other_channels()
    {
        var song = OneNote(Waveform.Square);
        var other = song.Channels[0].Clone();
        other.Pan = 1;              // other channel only on the right
        song.Channels[0].Pan = -1;  // first only on the left
        song.Channels.Add(other);
        other.Solo = true;

        var samples = SongRenderer.Render(song, Rate);

        Assert.Equal(0f, Peak(Left(samples)));
        Assert.True(Peak(Right(samples)) > 0.1f);
    }

    [Fact]
    public void Muted_channel_is_silent()
    {
        var song = OneNote(Waveform.Square);
        song.Channels[0].Muted = true;

        Assert.Equal(0f, Peak(SongRenderer.Render(song, Rate)));
    }

    [Fact]
    public void Output_never_exceeds_full_scale_even_when_overloaded()
    {
        var song = DemoSong.Create();
        song.MasterVolume = 1;
        foreach (var channel in song.Channels)
        {
            channel.Instrument.Volume = 1;
            channel.Volume = 1;
        }

        var samples = SongRenderer.Render(song, Rate);

        Assert.All(samples, s => Assert.InRange(s, -1f, 1f));
        Assert.True(Peak(samples) > 0.5f); // ...and it's not silent.
    }

    [Fact]
    public void Master_volume_scales_the_output()
    {
        var song = OneNote(Waveform.Square);
        song.MasterVolume = 0.8;
        float loud = Peak(SongRenderer.Render(song, Rate));
        song.MasterVolume = 0.4;
        float quiet = Peak(SongRenderer.Render(song, Rate));

        Assert.InRange(quiet / loud, 0.45, 0.55);
    }

    [Fact]
    public void Noise_is_noisy_and_not_stuck()
    {
        var left = Left(SongRenderer.Render(OneNote(Waveform.Noise, 72), Rate));

        int positive = left.Skip(Rate).Take(Rate).Count(s => s > 0);
        Assert.InRange(positive, Rate * 0.35, Rate * 0.65);
    }

    [Fact]
    public void Note_is_released_after_its_length()
    {
        var samples = SongRenderer.Render(OneNote(Waveform.Square), Rate);

        // Note lasts 4 s, release is 10 ms: it must be audible at 3.9 s and silent from 4.05 s on.
        Assert.True(Peak(samples.AsSpan((int)(3.9 * Rate) * 2, 2000)) > 0.1f);
        int silentFrom = (int)(4.05 * Rate) * 2;
        if (silentFrom < samples.Length)
            Assert.Equal(0f, Peak(samples.AsSpan(silentFrom)));
    }

    [Fact]
    public void Triplets_start_exactly_a_third_of_a_beat_apart()
    {
        // Three triplet eighths in the first beat at 60 bpm: starts at 0, 1/3 s and 2/3 s.
        var pattern = new Pattern();
        int third = Beat / 3;
        for (int i = 0; i < 3; i++)
            pattern.Add(new Note(69, i * third, third / 2));
        var song = OneNote(Waveform.Square);
        song.Channels[0].Patterns[0] = pattern;

        var left = Left(SongRenderer.Render(song, Rate));

        foreach (double expected in (double[])[0, 1 / 3.0, 2 / 3.0])
        {
            int first = Array.FindIndex(left, (int)(expected * Rate), s => s != 0);
            Assert.InRange(first / (double)Rate, expected, expected + 0.006); // within one tick
        }
    }

    [Fact]
    public void Wav_file_has_valid_stereo_header_and_size()
    {
        float[] samples = [0f, 0.5f, -0.5f, 1f];
        using var stream = new MemoryStream();

        WavWriter.Write(stream, samples, Rate, channels: 2);

        var bytes = stream.ToArray();
        Assert.Equal(44 + samples.Length * 2, bytes.Length);
        Assert.Equal("RIFF"u8.ToArray(), bytes[..4]);
        Assert.Equal(2, BitConverter.ToInt16(bytes, 22));
        Assert.Equal(Rate, BitConverter.ToInt32(bytes, 24));
        Assert.Equal(Rate * 4, BitConverter.ToInt32(bytes, 28)); // bytes per second
        Assert.Equal(short.MaxValue, BitConverter.ToInt16(bytes, 44 + 6));
    }
}
