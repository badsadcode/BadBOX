namespace BadBox.Core;

/// <summary>
/// How the four FM operators connect. "A→B" means A modulates B; operators not modulating anything
/// are carriers and are heard. Operator 1 is always a carrier.
/// </summary>
public enum FmAlgorithm
{
    /// <summary>4→3→2→1. One carrier, deep chain: the richest and harshest.</summary>
    Serial,
    /// <summary>3→2→1 and 4→1.</summary>
    Branch,
    /// <summary>2→1 and 4→3: two independent pairs, both heard.</summary>
    TwoPairs,
    /// <summary>2, 3 and 4 all modulate 1.</summary>
    ThreeToOne,
    /// <summary>4 modulates 1, 2 and 3, which are all heard.</summary>
    OneToThree,
    /// <summary>All four heard, no modulation: an organ-like sum of sines.</summary>
    Additive,
}

public sealed class FmOperator
{
    /// <summary>Frequency as a multiple of the note's frequency.</summary>
    public double Ratio { get; set; } = 1;

    /// <summary>For carriers: loudness. For modulators: modulation depth (brightness). 0 to 1.</summary>
    public double Level { get; set; }

    /// <summary>Seconds for this operator to fade out after the note starts. 0 = no fade (stays at its level).</summary>
    public double Decay { get; set; }

    public FmOperator Clone() => (FmOperator)MemberwiseClone();
}

public sealed class FmSettings
{
    public const int OperatorCount = 4;

    /// <summary>The ratios offered in the editor. Whole numbers sound harmonic; .5s add bell-like tones.</summary>
    public static IReadOnlyList<double> Ratios { get; } = [0.5, 1, 1.5, 2, 2.5, 3, 3.5, 4, 5, 6, 7, 8, 9, 10, 11, 12, 14, 16];

    public FmAlgorithm Algorithm { get; set; } = FmAlgorithm.Serial;

    /// <summary>Operator 4 modulating itself, 0 to 1: adds grit, towards noise at the top.</summary>
    public double Feedback { get; set; }

    public FmOperator[] Operators { get; set; } =
    [
        new() { Ratio = 1, Level = 1 },
        new() { Ratio = 2, Level = 0.4 },
        new() { Ratio = 1, Level = 0 },
        new() { Ratio = 1, Level = 0 },
    ];

    public FmSettings Clone() => new()
    {
        Algorithm = Algorithm,
        Feedback = Feedback,
        Operators = [.. Operators.Select(o => o.Clone())],
    };

    /// <summary>Which operators (0-based) are heard for an algorithm.</summary>
    public static bool IsCarrier(FmAlgorithm algorithm, int op) => algorithm switch
    {
        FmAlgorithm.TwoPairs => op is 0 or 2,
        FmAlgorithm.OneToThree => op is 0 or 1 or 2,
        FmAlgorithm.Additive => true,
        _ => op == 0,
    };
}
