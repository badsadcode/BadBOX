using BadBox.Core;

namespace BadBox.Audio;

/// <summary>Renders a whole song offline, as fast as the CPU allows. Used for WAV export and tests.</summary>
public static class SongRenderer
{
    public const int DefaultSampleRate = 44100;

    /// <summary>Plays the song once, then keeps going until every note has faded out (capped at 10 seconds of tail).</summary>
    public static float[] Render(Song song, int sampleRate = DefaultSampleRate)
    {
        var sequencer = new Sequencer(song, sampleRate) { Loop = false };
        var output = new List<float>((int)(song.TotalSteps * song.SecondsPerStep * sampleRate) + sampleRate);
        var block = new float[1024];
        int maxTailBlocks = 10 * sampleRate / block.Length;
        int songBlocks = (int)Math.Ceiling(song.TotalSteps * song.SecondsPerStep * sampleRate / block.Length);

        for (int i = 0; i < songBlocks + maxTailBlocks; i++)
        {
            sequencer.Read(block);
            output.AddRange(block);
            if (i >= songBlocks && sequencer.IsFinished)
                break;
        }
        return [.. output];
    }

    public static void ExportWav(Song song, string path, int sampleRate = DefaultSampleRate)
    {
        var samples = Render(song, sampleRate);
        using var file = File.Create(path);
        WavWriter.Write(file, samples, sampleRate);
    }
}
