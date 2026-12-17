using System.Text.Json.Serialization;

namespace BadBox.Core;

/// <summary>
/// One note inside a pattern.
/// </summary>
/// <param name="Pitch">MIDI note number (60 = middle C, 69 = A4 = 440 Hz).</param>
/// <param name="Start">First step of the note, counted from the start of the pattern.</param>
/// <param name="Length">Duration in steps (at least 1).</param>
public readonly record struct Note(int Pitch, int Start, int Length)
{
    /// <summary>First step after the note has ended.</summary>
    [JsonIgnore] public int End => Start + Length;

    public bool Covers(int pitch, int step) => Pitch == pitch && step >= Start && step < End;
}
