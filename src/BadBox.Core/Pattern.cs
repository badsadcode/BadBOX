using System.Collections.Immutable;

namespace BadBox.Core;

/// <summary>
/// A bar's worth of notes for one channel. Channels reuse patterns across bars via <see cref="Channel.Sequence"/>.
/// </summary>
/// <remarks>
/// Threading: the audio thread reads <see cref="Notes"/> while the UI edits it. The list is immutable and
/// every edit swaps in a whole new list, so a reader always sees a complete, consistent snapshot.
/// Only one thread (the UI) is expected to write.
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

    /// <summary>Returns the note that sounds at the given pitch and step, if any.</summary>
    public Note? FindAt(int pitch, int step)
    {
        foreach (var note in Notes)
        {
            if (note.Covers(pitch, step))
                return note;
        }
        return null;
    }

    /// <summary>Replaces <paramref name="oldNote"/> with <paramref name="newNote"/> in one swap.</summary>
    public void Replace(Note oldNote, Note newNote) => Notes = Notes.Replace(oldNote, newNote);
}
