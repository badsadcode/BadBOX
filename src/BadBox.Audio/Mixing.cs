namespace BadBox.Audio;

/// <summary>The final gain stage, shared by everything that mixes voices so levels match.</summary>
internal static class Mixing
{
    /// <summary>Overall gain before the soft clipper, so four loud channels don't distort.</summary>
    public const float MasterGain = 0.35f;

    /// <summary>tanh soft-clips: quiet signals pass almost unchanged, loud peaks are rounded off instead of cracking.</summary>
    public static float Master(float mix) => MathF.Tanh(mix * MasterGain);
}
