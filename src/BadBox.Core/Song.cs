using System.Text.Json.Serialization;

namespace BadBox.Core;

/// <summary>The whole project: tempo, length, loop and channels. This is what gets saved to disk.</summary>
public sealed class Song
{
    /// <summary>
    /// Bump this when the file format changes in a way that needs migration (see <see cref="SongSerializer"/>).
    /// 1: positions in grid steps. 2: positions in ticks; channel volume/pan/solo; loop; master volume.
    /// 3: full instruments (FM, filter, unison, vibrato, glide, pitch envelope, effects). Only adds fields with
    ///    neutral defaults, so version 2 files load as they are.
    /// 4: note velocity; song key and scale. Also only new fields with neutral defaults. The version still goes
    ///    up so an older BadBox refuses the file instead of silently dropping velocities.
    /// </summary>
    public const int CurrentFormatVersion = 4;

    /// <summary>
    /// Timing resolution. 96 divides evenly by 2, 3, 4, 6, 8, 12, 16, 24 and 32, so every common grid
    /// (including triplets) lands on whole ticks.
    /// </summary>
    public const int TicksPerBeat = 96;

    public const int MaxBars = 999;
    public const int MaxChannels = 32;

    public int FormatVersion { get; set; } = CurrentFormatVersion;
    public string Name { get; set; } = "Untitled";

    /// <summary>Beats per minute.</summary>
    public double Tempo { get; set; } = 120;

    /// <summary>Time signature numerator (beats are quarter notes). A pattern is one bar long.</summary>
    public int BeatsPerBar { get; set; } = 4;
    public int BarCount { get; set; } = 8;

    /// <summary>Editor snap: grid cells per beat. 4 = sixteenths, 3 = eighth-note triplets. Saved with the song for convenience.</summary>
    public int GridPerBeat { get; set; } = 4;

    /// <summary>First bar of the loop that playback repeats.</summary>
    public int LoopStart { get; set; }

    /// <summary>Number of bars in the loop.</summary>
    public int LoopLength { get; set; } = 8;

    /// <summary>Key note of the song, 0 = C … 11 = B. With <see cref="Scale"/>, highlights fitting notes in the editor.</summary>
    public int Key { get; set; }

    public ScaleType Scale { get; set; } = ScaleType.Chromatic;

    /// <summary>Master output level, 0 to 1.</summary>
    public double MasterVolume { get; set; } = 0.8;

    public List<Channel> Channels { get; set; } = [];

    [JsonIgnore] public int TicksPerBar => TicksPerBeat * BeatsPerBar;
    [JsonIgnore] public int TotalTicks => TicksPerBar * BarCount;
    [JsonIgnore] public int GridTicks => TicksPerBeat / GridPerBeat;
    [JsonIgnore] public double SecondsPerTick => 60.0 / (Tempo * TicksPerBeat);
    [JsonIgnore] public int LoopEnd => LoopStart + LoopLength;

    /// <summary>Grid choices that divide a beat into whole ticks.</summary>
    public static IReadOnlyList<int> ValidGrids { get; } = [1, 2, 3, 4, 6, 8, 12, 16, 24, 32];

    /// <summary>Clamps settings to sane ranges and makes every channel's sequence match <see cref="BarCount"/>.</summary>
    public void Normalize()
    {
        Tempo = Math.Clamp(Tempo, 20, 999);
        BeatsPerBar = Math.Clamp(BeatsPerBar, 1, 16);
        BarCount = Math.Clamp(BarCount, 1, MaxBars);
        if (!ValidGrids.Contains(GridPerBeat))
            GridPerBeat = 4;
        LoopStart = Math.Clamp(LoopStart, 0, BarCount - 1);
        LoopLength = Math.Clamp(LoopLength, 1, BarCount - LoopStart);
        MasterVolume = Math.Clamp(MasterVolume, 0, 1);
        Key = ((Key % 12) + 12) % 12;

        foreach (var channel in Channels)
        {
            channel.Volume = Math.Clamp(channel.Volume, 0, 1);
            channel.Pan = Math.Clamp(channel.Pan, -1, 1);
            channel.Instrument.Normalize();
            if (channel.Sequence.Length != BarCount)
            {
                var sequence = channel.Sequence;
                Array.Resize(ref sequence, BarCount);
                channel.Sequence = sequence;
            }
        }
    }
}
