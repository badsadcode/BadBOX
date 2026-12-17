namespace BadBox.Core;

public enum ScaleType
{
    /// <summary>No scale: all twelve notes.</summary>
    Chromatic,
    Major,
    Minor,
    HarmonicMinor,
    Dorian,
    Phrygian,
    Lydian,
    Mixolydian,
    MajorPentatonic,
    MinorPentatonic,
    Blues,
}

/// <summary>Which notes belong to a scale. Purely a guide for the editor: it never changes what plays.</summary>
public static class Scales
{
    public static IReadOnlyList<string> KeyNames { get; } = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    /// <summary>Semitones above the key note.</summary>
    public static IReadOnlyList<int> Intervals(ScaleType scale) => scale switch
    {
        ScaleType.Major => [0, 2, 4, 5, 7, 9, 11],
        ScaleType.Minor => [0, 2, 3, 5, 7, 8, 10],
        ScaleType.HarmonicMinor => [0, 2, 3, 5, 7, 8, 11],
        ScaleType.Dorian => [0, 2, 3, 5, 7, 9, 10],
        ScaleType.Phrygian => [0, 1, 3, 5, 7, 8, 10],
        ScaleType.Lydian => [0, 2, 4, 6, 7, 9, 11],
        ScaleType.Mixolydian => [0, 2, 4, 5, 7, 9, 10],
        ScaleType.MajorPentatonic => [0, 2, 4, 7, 9],
        ScaleType.MinorPentatonic => [0, 3, 5, 7, 10],
        ScaleType.Blues => [0, 3, 5, 6, 7, 10],
        _ => [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11],
    };

    public static bool Contains(ScaleType scale, int key, int pitch) =>
        Intervals(scale).Contains(((pitch - key) % 12 + 12) % 12);

    public static bool IsRoot(int key, int pitch) => ((pitch - key) % 12 + 12) % 12 == 0;

    public static string Name(ScaleType scale) => scale switch
    {
        ScaleType.Chromatic => "No scale",
        ScaleType.HarmonicMinor => "Harmonic minor",
        ScaleType.MajorPentatonic => "Major pentatonic",
        ScaleType.MinorPentatonic => "Minor pentatonic",
        _ => scale.ToString(),
    };
}
