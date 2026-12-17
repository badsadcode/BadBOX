namespace BadBox.Audio;

public static class Panning
{
    /// <summary>
    /// Equal-power pan law: a sound keeps the same loudness as it moves across. Centre is about -3 dB per side.
    /// </summary>
    public static (float Left, float Right) Gains(float pan, float volume)
    {
        // Exact at the extremes: cos(π/2) is 6e-17 in floating point, not 0, and "hard left" should mean silence on the right.
        if (pan <= -1f)
            return (volume, 0f);
        if (pan >= 1f)
            return (0f, volume);
        double angle = (Math.Clamp(pan, -1f, 1f) + 1) * Math.PI / 4; // 0 = hard left, π/2 = hard right
        return ((float)(Math.Cos(angle) * volume), (float)(Math.Sin(angle) * volume));
    }
}
