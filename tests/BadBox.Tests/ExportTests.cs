using System.Buffers.Binary;
using BadBox.Audio;
using BadBox.Core;

namespace BadBox.Tests;

public class ExportTests
{
    private static byte[] WriteWav(float[] samples, WavFormat format, int rate = 44100, bool dither = false)
    {
        using var stream = new MemoryStream();
        WavWriter.Write(stream, samples, rate, 2, format, dither);
        return stream.ToArray();
    }

    /// <summary>Finds a chunk by its 4-letter id; returns (offset of its data, size).</summary>
    private static (int Offset, int Size) Chunk(byte[] wav, string id)
    {
        int at = 12;
        while (at + 8 <= wav.Length)
        {
            int size = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(at + 4));
            if (System.Text.Encoding.ASCII.GetString(wav, at, 4) == id)
                return (at + 8, size);
            at += 8 + size + (size & 1);
        }
        throw new InvalidDataException($"No {id} chunk");
    }

    [Fact]
    public void Wav_24_bit_has_the_right_header_and_full_scale_values()
    {
        var wav = WriteWav([1f, -1f, 0.5f, 0f], WavFormat.Pcm24, rate: 48000);

        var (fmt, _) = Chunk(wav, "fmt ");
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(fmt)));          // PCM
        Assert.Equal(48000, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(fmt + 4)));
        Assert.Equal(48000 * 2 * 3, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(fmt + 8)));
        Assert.Equal(24, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(fmt + 14)));
        var (data, size) = Chunk(wav, "data");
        Assert.Equal(12, size);
        int Sample(int i) => (wav[data + 3 * i] | wav[data + 3 * i + 1] << 8 | (sbyte)wav[data + 3 * i + 2] << 16);
        Assert.Equal([8_388_607, -8_388_607, 4_194_304, 0], Enumerable.Range(0, 4).Select(Sample));
        Assert.Equal(wav.Length - 8, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(4))); // RIFF size
    }

    [Fact]
    public void Wav_float_keeps_values_above_full_scale_and_has_a_fact_chunk()
    {
        var wav = WriteWav([1.5f, -0.25f, 0f, 2f], WavFormat.Float32);

        var (fmt, fmtSize) = Chunk(wav, "fmt ");
        Assert.Equal(18, fmtSize);
        Assert.Equal(3, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(fmt)));          // IEEE float
        var (fact, _) = Chunk(wav, "fact");
        Assert.Equal(2, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(fact)));           // 2 stereo frames
        var (data, size) = Chunk(wav, "data");
        Assert.Equal(16, size);
        Assert.Equal([1.5f, -0.25f, 0f, 2f],
            Enumerable.Range(0, 4).Select(i => BinaryPrimitives.ReadSingleLittleEndian(wav.AsSpan(data + 4 * i))));
        Assert.Equal(wav.Length - 8, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(4)));
    }

    [Fact]
    public void Dithered_16_bit_stays_within_one_step_and_is_repeatable()
    {
        var samples = Enumerable.Range(0, 2000).Select(i => (float)Math.Sin(i * 0.01) * 0.3f).ToArray();

        var plain = WriteWav(samples, WavFormat.Pcm16);
        var dithered = WriteWav(samples, WavFormat.Pcm16, dither: true);

        Assert.Equal(dithered, WriteWav(samples, WavFormat.Pcm16, dither: true)); // same song, same file
        var (data, size) = Chunk(plain, "data");
        int differences = 0;
        for (int i = 0; i < size / 2; i++)
        {
            int a = BinaryPrimitives.ReadInt16LittleEndian(plain.AsSpan(data + 2 * i));
            int b = BinaryPrimitives.ReadInt16LittleEndian(dithered.AsSpan(data + 2 * i));
            Assert.InRange(b - a, -1, 1);
            if (a != b) differences++;
        }
        Assert.True(differences > 100); // it does actually dither
    }

    [Fact]
    public void Stems_add_up_exactly_to_the_mix()
    {
        var song = DemoSong.Create();
        song.MasterVolume = 0.25; // quiet enough that the mix never reaches the limiter
        var snapshot = SongSnapshot.From(song);

        var mix = SongRenderer.Render(snapshot);
        var stems = SongRenderer.RenderStems(snapshot);

        Assert.Equal(song.Channels.Count, stems.Count);
        Assert.All(stems, s => Assert.Equal(stems[0].Samples.Length, s.Samples.Length)); // all the same length
        for (int i = 0; i < mix.Length; i++)
        {
            float sum = 0;
            foreach (var stem in stems)
                sum += stem.Samples[i];
            Assert.True(Math.Abs(sum - mix[i]) < 1e-4f, $"sample {i}: stems {sum} vs mix {mix[i]}");
        }
    }

    [Fact]
    public void Stems_follow_mute_and_solo()
    {
        var song = DemoSong.Create();
        song.Channels[1].Muted = true;
        Assert.DoesNotContain(1, SongRenderer.RenderStems(SongSnapshot.From(song)).Select(s => s.ChannelIndex));

        song.Channels[3].Solo = true;
        Assert.Equal([3], SongRenderer.RenderStems(SongSnapshot.From(song)).Select(s => s.ChannelIndex));
    }

    [Theory]
    [InlineData(48000)]
    [InlineData(96000)]
    public void Other_sample_rates_keep_the_pitch(int rate)
    {
        var song = AudioTests.OneNote(Waveform.Sine);
        var left = AudioTests.Left(SongRenderer.Render(song, rate));

        int crossings = 0;
        for (int i = rate + 1; i < 2 * rate; i++)
            if (left[i - 1] < 0 && left[i] >= 0)
                crossings++;

        Assert.InRange(crossings, 438, 442); // one second at A4 = 440 Hz
    }
}
