namespace BadBox.Core;

/// <summary>One track of the song: an instrument, its patterns, and which pattern plays in each bar.</summary>
public sealed class Channel
{
    public string Name { get; set; } = "Channel";
    public Instrument Instrument { get; set; } = new();
    public List<Pattern> Patterns { get; set; } = [];

    /// <summary>
    /// Pattern number per bar. 0 means silence; 1 means <c>Patterns[0]</c>, and so on.
    /// Its length should equal <see cref="Song.BarCount"/>; <see cref="Song.Normalize"/> fixes it if not.
    /// </summary>
    public int[] Sequence { get; set; } = [];

    public bool Muted { get; set; }

    /// <summary>The pattern played in <paramref name="bar"/>, or null for silence or an invalid number.</summary>
    public Pattern? PatternAt(int bar)
    {
        if ((uint)bar >= (uint)Sequence.Length)
            return null;
        int number = Sequence[bar];
        return number >= 1 && number <= Patterns.Count ? Patterns[number - 1] : null;
    }
}
