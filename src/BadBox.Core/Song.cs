using System.Text.Json.Serialization;

namespace BadBox.Core;

/// <summary>The whole project: tempo, grid settings and channels. This is what gets saved to disk.</summary>
public sealed class Song
{
    /// <summary>Bump this when the file format changes in a way that needs migration.</summary>
    public const int CurrentFormatVersion = 1;

    public int FormatVersion { get; set; } = CurrentFormatVersion;
    public string Name { get; set; } = "Untitled";

    /// <summary>Beats per minute.</summary>
    public double Tempo { get; set; } = 120;

    /// <summary>Grid resolution: 4 steps per beat = sixteenth notes.</summary>
    public int StepsPerBeat { get; set; } = 4;
    public int BeatsPerBar { get; set; } = 4;
    public int BarCount { get; set; } = 8;
    public List<Channel> Channels { get; set; } = [];

    [JsonIgnore] public int StepsPerBar => StepsPerBeat * BeatsPerBar;
    [JsonIgnore] public int TotalSteps => StepsPerBar * BarCount;

    /// <summary>Seconds per step at the current tempo.</summary>
    [JsonIgnore] public double SecondsPerStep => 60.0 / (Tempo * StepsPerBeat);

    /// <summary>Clamps settings to sane ranges and makes every channel's sequence match <see cref="BarCount"/>.</summary>
    public void Normalize()
    {
        Tempo = Math.Clamp(Tempo, 20, 999);
        StepsPerBeat = Math.Clamp(StepsPerBeat, 1, 16);
        BeatsPerBar = Math.Clamp(BeatsPerBar, 1, 16);
        BarCount = Math.Clamp(BarCount, 1, 1024);

        foreach (var channel in Channels)
        {
            if (channel.Sequence.Length != BarCount)
            {
                var sequence = channel.Sequence;
                Array.Resize(ref sequence, BarCount);
                channel.Sequence = sequence;
            }
        }
    }
}
