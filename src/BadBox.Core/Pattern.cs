using System.Collections.Immutable;

namespace BadBox.Core;

/// <summary>
/// A bar's worth of notes for one channel. Channels reuse patterns across bars via <see cref="Channel.Sequence"/>.
/// </summary>
/// <remarks>
/// The note list is immutable and every edit swaps in a new list, which makes taking a snapshot for the
/// audio thread free (see BadBox.Audio.SongSnapshot) and keeps undo simple.
/// </remarks>
public sealed class Pattern
{
    public ImmutableArray<Note> Notes { get; set; } = ImmutableArray<Note>.Empty;

    public void Add(Note note) => Notes = Notes.Add(note);

    public bool Remove(Note note)
    {
        var before = Notes;
        Notes = before.Remove(note);
        return Notes.Length != before.Length;
    }

    /// <summary>Returns the note that sounds at the given pitch and tick, if any.</summary>
    public Note? FindAt(int pitch, int tick)
    {
        foreach (var note in Notes)
        {
            if (note.Covers(pitch, tick))
                return note;
        }
        return null;
    }

    /// <summary>Replaces <paramref name="oldNote"/> with <paramref name="newNote"/> in one swap.</summary>
    public void Replace(Note oldNote, Note newNote) => Notes = Notes.Replace(oldNote, newNote);

    public Pattern Clone() => new() { Notes = Notes };
}
