using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using BadBox.Core;
using DryNote = Melanchall.DryWetMidi.Interaction.Note;
using Note = BadBox.Core.Note;

namespace BadBox.Midi;

/// <summary>The result of importing a MIDI file: the song, plus anything that couldn't come across exactly.</summary>
public sealed record MidiImport(Song Song, IReadOnlyList<string> Warnings);

/// <summary>
/// Converts between BadBox songs and standard MIDI files (.mid), so songs can move to and from other music
/// software. Only notes, tempo, time signature and names travel: sounds are BadBox's own.
/// </summary>
public static class MidiFiles
{
    public const string FileExtension = ".mid";

    // The General MIDI drum channel (channel 10, counted from 1). Exported tracks avoid it, so other programs
    // don't play BadBox's melodic parts on a drum kit; imported notes on it are treated as drums.
    private const int DrumChannel = 9;

    // ---- Export ---------------------------------------------------------------------------------

    /// <summary>
    /// Writes the whole song (not just the loop) as a type 1 MIDI file: a conductor track with tempo and time
    /// signature, then one track per channel. BadBox's 96 ticks per beat is used as the MIDI resolution, so
    /// timing is exact. Muted channels are included (muting is a playback choice, not part of the music).
    /// </summary>
    public static void Export(Song song, Stream stream)
    {
        var tracks = new List<TrackChunk> { ConductorTrack(song) };
        for (int c = 0; c < song.Channels.Count; c++)
            tracks.Add(ChannelTrack(song, song.Channels[c], MidiChannelFor(c)));

        var file = new MidiFile(tracks) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Song.TicksPerBeat) };
        file.Write(stream, MidiFileFormat.MultiTrack);
    }

    /// <summary>MIDI channels 1–9 and 11–16 in turn (skipping the drum channel).</summary>
    private static FourBitNumber MidiChannelFor(int channelIndex)
    {
        int channel = channelIndex % 15;
        return (FourBitNumber)(channel >= DrumChannel ? channel + 1 : channel);
    }

    private static TrackChunk ConductorTrack(Song song)
    {
        long microsecondsPerBeat = (long)Math.Round(60_000_000 / song.Tempo);
        return new TrackChunk(
            new SequenceTrackNameEvent(song.Name),
            new SetTempoEvent(microsecondsPerBeat),
            new TimeSignatureEvent((byte)song.BeatsPerBar, 4));
    }

    private static TrackChunk ChannelTrack(Song song, Channel channel, FourBitNumber midiChannel)
    {
        // (time, isNoteOn, pitch, velocity): offs sort before ons at the same time, so repeated notes retrigger.
        var events = new List<(long Time, bool On, int Pitch, int Velocity)>();
        for (int bar = 0; bar < song.BarCount; bar++)
        {
            if (channel.PatternAt(bar) is not { } pattern)
                continue;
            long barStart = (long)bar * song.TicksPerBar;
            foreach (var note in pattern.Notes)
            {
                if (note.Start >= song.TicksPerBar || note.Pitch is < 0 or > 127)
                    continue; // past the bar's end: silent in BadBox too
                int velocity = Math.Clamp((int)Math.Round(note.Velocity * 127), 1, 127);
                events.Add((barStart + note.Start, true, note.Pitch, velocity));
                events.Add((barStart + note.Start + note.Length, false, note.Pitch, 0));
            }
        }
        events.Sort((a, b) => a.Time != b.Time ? a.Time.CompareTo(b.Time) : a.On.CompareTo(b.On));

        var midiEvents = new List<MidiEvent> { new SequenceTrackNameEvent(channel.Name) };
        long previous = 0;
        foreach (var e in events)
        {
            MidiEvent midiEvent = e.On
                ? new NoteOnEvent((SevenBitNumber)e.Pitch, (SevenBitNumber)e.Velocity) { Channel = midiChannel }
                : new NoteOffEvent((SevenBitNumber)e.Pitch, (SevenBitNumber)0) { Channel = midiChannel };
            midiEvent.DeltaTime = e.Time - previous;
            previous = e.Time;
            midiEvents.Add(midiEvent);
        }
        return new TrackChunk(midiEvents);
    }

    // ---- Import ---------------------------------------------------------------------------------

    /// <summary>
    /// Reads a MIDI file into a new song. Each track + MIDI channel with notes becomes a BadBox channel; each bar's
    /// notes become a pattern, and bars with the same notes share one. Notes longer than their bar are kept long.
    /// </summary>
    public static MidiImport Import(Stream stream, string name)
    {
        var warnings = new List<string>();
        var file = MidiFile.Read(stream, new ReadingSettings
        {
            // Real-world files are often slightly broken; take what's readable instead of refusing the file.
            NotEnoughBytesPolicy = NotEnoughBytesPolicy.Ignore,
            InvalidChunkSizePolicy = InvalidChunkSizePolicy.Ignore,
            NoHeaderChunkPolicy = NoHeaderChunkPolicy.Ignore,
            UnknownChannelEventPolicy = UnknownChannelEventPolicy.SkipStatusByteAndOneDataByte,
            MissedEndOfTrackPolicy = MissedEndOfTrackPolicy.Ignore,
        });
        if (file.TimeDivision is not TicksPerQuarterNoteTimeDivision division)
            throw new InvalidDataException("This MIDI file uses SMPTE (video) timing, which BadBox can't read.");

        var song = new Song { Name = name };
        var tempoMap = file.GetTempoMap();
        song.Tempo = Math.Round(tempoMap.GetTempoAtTime(new MidiTimeSpan(0)).BeatsPerMinute, 2);
        // "After the start": the library doesn't list a starting tempo equal to its default as a change.
        if (tempoMap.GetTempoChanges().Any(change => change.Time > 0))
            warnings.Add($"The file changes tempo; BadBox songs have one tempo, so it plays at the first ({song.Tempo:0.#} BPM) throughout.");

        var signature = tempoMap.GetTimeSignatureAtTime(new MidiTimeSpan(0));
        double beats = signature.Numerator * 4.0 / signature.Denominator; // in quarter notes
        song.BeatsPerBar = beats == Math.Floor(beats) && beats is >= 1 and <= 16 ? (int)beats : 4;
        if (song.BeatsPerBar != (int)beats || signature.Denominator != 4)
            warnings.Add($"Time signature {signature.Numerator}/{signature.Denominator} became {song.BeatsPerBar}/4.");
        if (tempoMap.GetTimeSignatureChanges().Any(change => change.Time > 0))
            warnings.Add("The file changes time signature; BadBox uses the first one throughout.");

        // Group notes by track and MIDI channel: one BadBox channel each.
        double scale = (double)Song.TicksPerBeat / division.TicksPerQuarterNote;
        var parts = new List<(string Name, bool Drums, List<Note> Notes)>();
        int trackNumber = 0;
        foreach (var track in file.GetTrackChunks())
        {
            trackNumber++;
            string trackName = track.Events.OfType<SequenceTrackNameEvent>().FirstOrDefault()?.Text?.Trim() is { Length: > 0 } n
                ? n : $"Track {trackNumber}";
            foreach (var group in track.GetNotes().GroupBy(note => (int)note.Channel).OrderBy(g => g.Key))
            {
                bool drums = group.Key == DrumChannel;
                var notes = group.Select(note => ToNote(note, scale)).ToList();
                parts.Add((drums && !trackName.Contains("drum", StringComparison.OrdinalIgnoreCase) ? $"{trackName} drums" : trackName, drums, notes));
            }
        }

        if (parts.Count == 0)
            warnings.Add("The file has no notes.");
        if (parts.Count > Song.MaxChannels)
        {
            warnings.Add($"The file has {parts.Count} parts; BadBox keeps the first {Song.MaxChannels}.");
            parts = parts[..Song.MaxChannels];
        }

        long end = parts.SelectMany(p => p.Notes).Select(n => (long)n.Start + n.Length).DefaultIfEmpty(1).Max();
        song.BarCount = (int)Math.Clamp((end + song.TicksPerBar - 1) / song.TicksPerBar, 1, Song.MaxBars);
        if ((end + song.TicksPerBar - 1) / song.TicksPerBar > Song.MaxBars)
            warnings.Add($"The song is longer than {Song.MaxBars} bars; the rest was left out.");
        song.LoopLength = song.BarCount;

        foreach (var (partName, drums, notes) in parts)
            song.Channels.Add(BuildChannel(song, partName, drums, notes));
        song.Normalize();
        return new MidiImport(song, warnings);
    }

    /// <summary>A MIDI note as a BadBox note in absolute ticks (Start counts from the song's beginning here).</summary>
    private static Note ToNote(DryNote note, double scale) => new(
        note.NoteNumber,
        (int)Math.Round(note.Time * scale),
        Math.Max(1, (int)Math.Round(note.Length * scale)),
        Math.Clamp(note.Velocity / 127.0, 0.05, 1));

    private static Channel BuildChannel(Song song, string name, bool drums, List<Note> notes)
    {
        var channel = new Channel { Name = name, Instrument = GuessInstrument(drums, notes), Sequence = new int[song.BarCount] };
        var patternsByContent = new Dictionary<string, int>();
        foreach (var bar in notes.GroupBy(n => n.Start / song.TicksPerBar).Where(g => g.Key < song.BarCount))
        {
            var inBar = bar.Select(n => n with { Start = n.Start - bar.Key * song.TicksPerBar })
                           .OrderBy(n => n.Start).ThenBy(n => n.Pitch).ToList();
            // Bars with exactly the same notes share a pattern, as they would in a song made in BadBox.
            string key = string.Join(";", inBar.Select(n => $"{n.Pitch},{n.Start},{n.Length},{n.Velocity:0.###}"));
            if (!patternsByContent.TryGetValue(key, out int number))
            {
                channel.Patterns.Add(new Pattern { Notes = [.. inBar] });
                number = channel.Patterns.Count;
                patternsByContent[key] = number;
            }
            channel.Sequence[bar.Key] = number;
        }
        return channel;
    }

    /// <summary>A starting sound: MIDI files don't carry BadBox instruments, so pick something fitting the part's range.</summary>
    private static Instrument GuessInstrument(bool drums, List<Note> notes)
    {
        double average = notes.Count == 0 ? 60 : notes.Average(n => n.Pitch);
        string preset = drums ? "Snare" : average < 48 ? "Triangle Bass" : average < 62 ? "Pluck" : "Square Lead";
        return BuiltInPresets.Get(preset) ?? new Instrument();
    }
}
