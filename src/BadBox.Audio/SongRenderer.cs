using BadBox.Core;

namespace BadBox.Audio;

/// <summary>Renders a whole song offline, as fast as the CPU allows. Used for WAV export and tests.</summary>
public static class SongRenderer
{
    public const int DefaultSampleRate = 44100;

    /// <summary>
    /// Plays the song once from bar 1 (ignoring the loop), then keeps going until every note has faded out
    /// (at most 10 seconds of tail). Returns interleaved stereo samples.
    /// </summary>
    /// <remarks>Takes a snapshot first, so the song can be edited while a long render runs on another thread.</remarks>
    public static float[] Render(Song song, int sampleRate = DefaultSampleRate) => Render(SongSnapshot.From(song), sampleRate);

    public static float[] Render(SongSnapshot song, int sampleRate = DefaultSampleRate) => Render(song, sampleRate, limit: true);

    /// <summary>
    /// One stereo track per audible channel (respecting mute and solo), all padded to the same length so they
    /// line up when imported elsewhere. Stems skip the master limiter, so together they add up exactly to the
    /// mix (minus any limiting the full mix would get).
    /// </summary>
    /// <param name="progress">Called before each stem with (stem number, total stems, channel index).</param>
    public static IReadOnlyList<(int ChannelIndex, float[] Samples)> RenderStems(SongSnapshot song, int sampleRate = DefaultSampleRate,
        Action<int, int, int>? progress = null)
    {
        var audible = Enumerable.Range(0, song.Channels.Length).Where(i => song.Channels[i].Audible).ToList();
        var stems = new List<(int, float[])>();
        for (int n = 0; n < audible.Count; n++)
        {
            progress?.Invoke(n + 1, audible.Count, audible[n]);
            stems.Add((audible[n], Render(song.WithOnlyChannel(audible[n]), sampleRate, limit: false)));
        }
        int length = stems.Count == 0 ? 0 : stems.Max(s => s.Item2.Length);
        return [.. stems.Select(s => (s.Item1, s.Item2.Length == length ? s.Item2 : [.. s.Item2, .. new float[length - s.Item2.Length]]))];
    }

    private static float[] Render(SongSnapshot song, int sampleRate, bool limit)
    {
        const int blockFrames = 1024;
        var sequencer = new Sequencer(song, sampleRate, loop: false);
        var master = new MasterBus(sampleRate);
        var block = new float[blockFrames * 2];

        double songSeconds = song.TotalTicks * song.SamplesPerTick(sampleRate) / sampleRate;
        int songBlocks = (int)Math.Ceiling(songSeconds * sampleRate / blockFrames);
        int maxTailBlocks = 10 * sampleRate / blockFrames;
        var output = new List<float>((songBlocks + sampleRate / blockFrames) * block.Length);

        for (int i = 0; i < songBlocks + maxTailBlocks; i++)
        {
            sequencer.Read(block);
            master.Process(block, song.MasterVolume, limit);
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
        WavWriter.Write(file, samples, sampleRate, channels: 2);
    }
}
