using System.Text.Json.Serialization;

namespace BadBox.Core;

/// <summary>
/// One note inside a pattern. Positions are in ticks: <see cref="Song.TicksPerBeat"/> per beat,
/// fine enough for sixteenths, thirty-seconds and triplets.
/// </summary>
/// <param name="Pitch">MIDI note number (60 = middle C, 69 = A4 = 440 Hz).</param>
/// <param name="Start">First tick of the note, counted from the start of the pattern (bar).</param>
/// <param name="Length">Duration in ticks (at least 1).</param>
/// <param name="Velocity">How hard the note is played, 0 to 1: scales its volume.</param>
public readonly record struct Note(int Pitch, int Start, int Length, double Velocity = 1.0)
{
    /// <summary>First tick after the note has ended.</summary>
    [JsonIgnore] public int End => Start + Length;

    public bool Covers(int pitch, int tick) => Pitch == pitch && tick >= Start && tick < End;
}
