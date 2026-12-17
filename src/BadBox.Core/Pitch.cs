namespace BadBox.Core;

/// <summary>Helpers for MIDI note numbers.</summary>
public static class Pitch
{
    private static readonly string[] Names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    /// <summary>Equal temperament, A4 (69) = 440 Hz.</summary>
    public static double ToFrequency(int midiNote) => 440.0 * Math.Pow(2.0, (midiNote - 69) / 12.0);

    /// <summary>"C4" for 60, "A#3" for 58, and so on.</summary>
    public static string Name(int midiNote) => $"{Names[Mod12(midiNote)]}{midiNote / 12 - 1}";

    public static bool IsBlackKey(int midiNote) => Names[Mod12(midiNote)].Length == 2;

    private static int Mod12(int n) => ((n % 12) + 12) % 12;
}
