using System.Text.Json.Serialization;

namespace BadBox.Core;

/// <summary>
/// One track of the song: an instrument, its patterns, which pattern plays in each bar,
/// and the mixer settings (volume, pan, mute, solo).
/// </summary>
public sealed class Channel
{
    private static int s_nextId;

    /// <summary>
    /// Identity for this run of the app only (not saved). Lets the audio engine keep a channel's
    /// sounding notes when the song is rearranged, e.g. a channel above it is deleted.
    /// </summary>
    [JsonIgnore] public int Id { get; } = Interlocked.Increment(ref s_nextId);

    public string Name { get; set; } = "Channel";
    public Instrument Instrument { get; set; } = new();
    public List<Pattern> Patterns { get; set; } = [];

    /// <summary>
    /// Pattern number per bar. 0 means silence; 1 means <c>Patterns[0]</c>, and so on.
    /// Its length should equal <see cref="Song.BarCount"/>; <see cref="Song.Normalize"/> fixes it if not.
    /// </summary>
    public int[] Sequence { get; set; } = [];

    /// <summary>Fader level, 0 to 1.</summary>
    public double Volume { get; set; } = 0.8;

    /// <summary>Stereo position: -1 = hard left, 0 = centre, +1 = hard right.</summary>
    public double Pan { get; set; }

    public bool Muted { get; set; }

    /// <summary>When any channel is soloed, only soloed channels are heard.</summary>
    public bool Solo { get; set; }

    /// <summary>The pattern played in <paramref name="bar"/>, or null for silence or an invalid number.</summary>
    public Pattern? PatternAt(int bar)
    {
        if ((uint)bar >= (uint)Sequence.Length)
            return null;
        int number = Sequence[bar];
        return number >= 1 && number <= Patterns.Count ? Patterns[number - 1] : null;
    }

    /// <summary>A deep copy (new patterns, new instrument) with a new <see cref="Id"/>.</summary>
    public Channel Clone() => new()
    {
        Name = Name,
        Instrument = Instrument.Clone(),
        Patterns = [.. Patterns.Select(p => p.Clone())],
        Sequence = (int[])Sequence.Clone(),
        Volume = Volume,
        Pan = Pan,
        Muted = Muted,
        Solo = Solo,
    };
}
