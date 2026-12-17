using System.Buffers.Binary;

namespace BadBox.Audio;

/// <summary>Writes float samples (interleaved if stereo) as a 16-bit PCM WAV file.</summary>
public static class WavWriter
{
    public static void Write(Stream stream, ReadOnlySpan<float> samples, int sampleRate, short channels = 2)
    {
        const short bitsPerSample = 16;
        int dataSize = samples.Length * sizeof(short);
        Span<byte> header = stackalloc byte[44];

        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], 36 + dataSize);
        "WAVE"u8.CopyTo(header[8..]);
        "fmt "u8.CopyTo(header[12..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[16..], 16);         // fmt chunk size
        BinaryPrimitives.WriteInt16LittleEndian(header[20..], 1);          // PCM
        BinaryPrimitives.WriteInt16LittleEndian(header[22..], channels);
        BinaryPrimitives.WriteInt32LittleEndian(header[24..], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(header[28..], sampleRate * channels * bitsPerSample / 8);
        BinaryPrimitives.WriteInt16LittleEndian(header[32..], (short)(channels * bitsPerSample / 8));
        BinaryPrimitives.WriteInt16LittleEndian(header[34..], bitsPerSample);
        "data"u8.CopyTo(header[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[40..], dataSize);
        stream.Write(header);

        var data = new byte[dataSize];
        for (int i = 0; i < samples.Length; i++)
        {
            short value = (short)Math.Round(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(i * 2), value);
        }
        stream.Write(data);
    }
}
