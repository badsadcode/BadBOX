using System.Buffers.Binary;

namespace BadBox.Audio;

public enum WavFormat
{
    /// <summary>16-bit integer, CD quality. Written with dither.</summary>
    Pcm16,
    /// <summary>24-bit integer: more headroom for further mixing.</summary>
    Pcm24,
    /// <summary>32-bit float: never clips, best for stems going into another program.</summary>
    Float32,
}

/// <summary>Writes float samples (interleaved if stereo) as a WAV file in 16-bit, 24-bit or 32-bit float.</summary>
public static class WavWriter
{
    private const short FormatPcm = 1;
    private const short FormatFloat = 3;

    public static int BytesPerSample(WavFormat format) => format switch
    {
        WavFormat.Pcm16 => 2,
        WavFormat.Pcm24 => 3,
        _ => 4,
    };

    /// <param name="dither">
    /// For 16-bit only: add a tiny bit of random noise (TPDF dither) before rounding, so quiet fades don't turn
    /// into gritty steps. Seeded, so the same song always gives the same file.
    /// </param>
    public static void Write(Stream stream, ReadOnlySpan<float> samples, int sampleRate, short channels = 2,
        WavFormat format = WavFormat.Pcm16, bool dither = false)
    {
        int bytes = BytesPerSample(format);
        int dataSize = samples.Length * bytes;
        bool isFloat = format == WavFormat.Float32;

        // Float WAVs need the longer "fmt" chunk (with an extension size field) and a "fact" chunk: some
        // programs refuse float files without them, even though many accept the short PCM layout.
        int fmtSize = isFloat ? 18 : 16;
        int factSize = isFloat ? 12 : 0;
        int headerSize = 12 + 8 + fmtSize + factSize + 8;
        var header = new byte[headerSize];
        var h = header.AsSpan();

        "RIFF"u8.CopyTo(h);
        BinaryPrimitives.WriteInt32LittleEndian(h[4..], headerSize - 8 + dataSize);
        "WAVE"u8.CopyTo(h[8..]);
        "fmt "u8.CopyTo(h[12..]);
        BinaryPrimitives.WriteInt32LittleEndian(h[16..], fmtSize);
        BinaryPrimitives.WriteInt16LittleEndian(h[20..], isFloat ? FormatFloat : FormatPcm);
        BinaryPrimitives.WriteInt16LittleEndian(h[22..], channels);
        BinaryPrimitives.WriteInt32LittleEndian(h[24..], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(h[28..], sampleRate * channels * bytes);
        BinaryPrimitives.WriteInt16LittleEndian(h[32..], (short)(channels * bytes));
        BinaryPrimitives.WriteInt16LittleEndian(h[34..], (short)(bytes * 8));
        int at = 36;
        if (isFloat)
        {
            BinaryPrimitives.WriteInt16LittleEndian(h[at..], 0); // no extension
            at += 2;
            "fact"u8.CopyTo(h[at..]);
            BinaryPrimitives.WriteInt32LittleEndian(h[(at + 4)..], 4);
            BinaryPrimitives.WriteInt32LittleEndian(h[(at + 8)..], samples.Length / channels); // sample frames
            at += 12;
        }
        "data"u8.CopyTo(h[at..]);
        BinaryPrimitives.WriteInt32LittleEndian(h[(at + 4)..], dataSize);
        stream.Write(header);

        var data = new byte[dataSize];
        var random = new Random(12345);
        for (int i = 0; i < samples.Length; i++)
        {
            var target = data.AsSpan(i * bytes);
            float sample = samples[i];
            switch (format)
            {
                case WavFormat.Pcm16:
                {
                    double scaled = Math.Clamp(sample, -1f, 1f) * short.MaxValue;
                    if (dither)
                        scaled += random.NextDouble() - random.NextDouble(); // triangular noise, ±1 step
                    BinaryPrimitives.WriteInt16LittleEndian(target, (short)Math.Clamp(Math.Round(scaled), short.MinValue, short.MaxValue));
                    break;
                }
                case WavFormat.Pcm24:
                {
                    int value = (int)Math.Round(Math.Clamp(sample, -1f, 1f) * 8_388_607);
                    target[0] = (byte)value;
                    target[1] = (byte)(value >> 8);
                    target[2] = (byte)(value >> 16);
                    break;
                }
                default:
                    BinaryPrimitives.WriteSingleLittleEndian(target, sample); // unclamped: float keeps peaks above 1
                    break;
            }
        }
        stream.Write(data);
    }
}
