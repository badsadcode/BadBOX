using System.Buffers.Binary;
using System.Text;

namespace BadBox.Audio.Transcription;

/// <summary>Audio read from a file: mono samples (-1..1) and their sample rate.</summary>
public sealed record MonoAudio(float[] Samples, int SampleRate)
{
    public double Seconds => (double)Samples.Length / SampleRate;
}

/// <summary>
/// Reads WAV files as written by phones, recorders and music programs: 8/16/24/32-bit PCM and 32/64-bit float,
/// any sample rate, any number of channels (mixed down to mono), including the "extensible" header variant.
/// </summary>
public static class WavReader
{
    private const int FormatPcm = 1, FormatFloat = 3, FormatExtensible = 0xFFFE;

    public static MonoAudio Read(Stream stream)
    {
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var data = memory.ToArray();
        if (data.Length < 12 || Encoding.ASCII.GetString(data, 0, 4) != "RIFF" || Encoding.ASCII.GetString(data, 8, 4) != "WAVE")
            throw new InvalidDataException("This isn't a WAV file.");

        int format = 0, channels = 0, sampleRate = 0, bits = 0;
        int dataOffset = -1, dataSize = 0;
        int at = 12;
        while (at + 8 <= data.Length)
        {
            string id = Encoding.ASCII.GetString(data, at, 4);
            int size = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at + 4));
            int body = at + 8;
            if (id == "fmt " && body + 16 <= data.Length)
            {
                format = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(body));
                channels = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(body + 2));
                sampleRate = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(body + 4));
                bits = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(body + 14));
                if (format == FormatExtensible && size >= 40 && body + 26 <= data.Length)
                    format = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(body + 24)); // the real format, from the sub-format GUID
            }
            else if (id == "data")
            {
                dataOffset = body;
                // Some recorders write a wrong (often 0 or huge) size while still recording: trust the file length.
                dataSize = size <= 0 || body + size > data.Length ? data.Length - body : size;
                break;
            }
            at = body + size + (size & 1); // chunks are padded to even sizes
        }

        if (dataOffset < 0 || channels <= 0 || sampleRate <= 0)
            throw new InvalidDataException("The WAV file has no readable audio.");
        if (format is not (FormatPcm or FormatFloat) || bits is not (8 or 16 or 24 or 32 or 64) || (format == FormatFloat && bits < 32))
            throw new InvalidDataException($"Unsupported WAV encoding (format {format}, {bits}-bit). Save it as ordinary PCM or float WAV.");

        int bytes = bits / 8;
        int frames = dataSize / (bytes * channels);
        var mono = new float[frames];
        var span = data.AsSpan(dataOffset);
        for (int f = 0; f < frames; f++)
        {
            double sum = 0;
            for (int c = 0; c < channels; c++)
                sum += Sample(span[((f * channels + c) * bytes)..], format, bits);
            mono[f] = (float)(sum / channels);
        }
        return new MonoAudio(mono, sampleRate);
    }

    private static double Sample(ReadOnlySpan<byte> b, int format, int bits) => (format, bits) switch
    {
        (FormatFloat, 32) => BinaryPrimitives.ReadSingleLittleEndian(b),
        (FormatFloat, 64) => BinaryPrimitives.ReadDoubleLittleEndian(b),
        (_, 8) => (b[0] - 128) / 128.0,                    // 8-bit WAV is unsigned
        (_, 16) => BinaryPrimitives.ReadInt16LittleEndian(b) / 32768.0,
        (_, 24) => (b[0] | b[1] << 8 | (sbyte)b[2] << 16) / 8388608.0,
        _ => BinaryPrimitives.ReadInt32LittleEndian(b) / 2147483648.0,
    };
}
