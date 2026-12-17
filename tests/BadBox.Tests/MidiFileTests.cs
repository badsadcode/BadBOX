using BadBox.Core;
using BadBox.Midi;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Note = BadBox.Core.Note;

namespace BadBox.Tests;

public class MidiFileTests
{
    /// <summary>Every note a channel plays, by absolute song position, regardless of how patterns are arranged.</summary>
    private static List<(int Pitch, long Start, int Length)> Played(Song song, Channel channel) =>
        [.. Enumerable.Range(0, song.BarCount)
            .SelectMany(bar => (channel.PatternAt(bar)?.Notes ?? []).Where(n => n.Start < song.TicksPerBar)
                .Select(n => (n.Pitch, (long)bar * song.TicksPerBar + n.Start, n.Length)))
            .Order()];

    private static MidiImport RoundTrip(Song song)
    {
        using var stream = new MemoryStream();
        MidiFiles.Export(song, stream);
        stream.Position = 0;
        return MidiFiles.Import(stream, song.Name);
    }

    [Fact]
    public void Demo_song_survives_export_and_import_note_for_note()
    {
        var song = DemoSong.Create();

        var imported = RoundTrip(song).Song;

        Assert.Equal(song.Tempo, imported.Tempo);
        Assert.Equal(song.BeatsPerBar, imported.BeatsPerBar);
        Assert.Equal(song.BarCount, imported.BarCount);
        Assert.Equal(song.Channels.Select(c => c.Name), imported.Channels.Select(c => c.Name));
        for (int c = 0; c < song.Channels.Count; c++)
            Assert.Equal(Played(song, song.Channels[c]), Played(imported, imported.Channels[c]));
    }

    [Fact]
    public void Repeated_bars_share_patterns_after_import()
    {
        var imported = RoundTrip(DemoSong.Create()).Song;

        // Lead plays patterns 1,2,1,3,1,2,1,3: three different bars.
        Assert.Equal(3, imported.Channels[0].Patterns.Count);
        Assert.Equal([1, 2, 1, 3, 1, 2, 1, 3], imported.Channels[0].Sequence);
    }

    [Fact]
    public void Velocity_comes_back_within_midi_precision()
    {
        var song = new Song { BarCount = 1, Channels = [new Channel { Name = "A", Sequence = [1],
            Patterns = [new Pattern { Notes = [new Note(60, 0, 24, 0.5), new Note(62, 24, 24, 1)] }] }] };
        song.Normalize();

        var notes = RoundTrip(song).Song.Channels[0].Patterns[0].Notes;

        Assert.Equal(0.5, notes[0].Velocity, 2);
        Assert.Equal(1.0, notes[1].Velocity, 2);
    }

    [Fact]
    public void Exported_tracks_avoid_the_drum_channel()
    {
        var song = DemoSong.Create();
        while (song.Channels.Count < 12)
            song.Channels.Add(song.Channels[0].Clone());
        using var stream = new MemoryStream();
        MidiFiles.Export(song, stream);
        stream.Position = 0;

        var channels = MidiFile.Read(stream).GetNotes().Select(n => (int)n.Channel).Distinct();

        Assert.DoesNotContain(9, channels);
    }

    /// <summary>Builds a MIDI file the way another program might: 480 ticks per beat, drums on channel 10.</summary>
    private static MemoryStream ForeignFile(int ticksPerBeat, params (string Name, int Channel, int Pitch, long Start, long Length)[] notes)
    {
        var tracks = notes.GroupBy(n => n.Name).Select(group =>
        {
            var events = new List<(long Time, MidiEvent Event)>();
            foreach (var n in group)
            {
                events.Add((n.Start, new NoteOnEvent((SevenBitNumber)n.Pitch, (SevenBitNumber)100) { Channel = (FourBitNumber)n.Channel }));
                events.Add((n.Start + n.Length, new NoteOffEvent((SevenBitNumber)n.Pitch, (SevenBitNumber)0) { Channel = (FourBitNumber)n.Channel }));
            }
            var ordered = new List<MidiEvent> { new SequenceTrackNameEvent(group.Key) };
            long previous = 0;
            foreach (var (time, e) in events.OrderBy(e => e.Time))
            {
                e.DeltaTime = time - previous;
                previous = time;
                ordered.Add(e);
            }
            return new TrackChunk(ordered);
        }).ToList();
        tracks.Insert(0, new TrackChunk(new SetTempoEvent(500_000), new TimeSignatureEvent(4, 4)));
        var stream = new MemoryStream();
        new MidiFile(tracks) { TimeDivision = new TicksPerQuarterNoteTimeDivision((short)ticksPerBeat) }
            .Write(stream, MidiFileFormat.MultiTrack);
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void Other_resolutions_are_scaled_to_badbox_ticks()
    {
        using var file = ForeignFile(480, ("Piano", 0, 60, 480, 240)); // beat 2, an eighth note long

        var import = MidiFiles.Import(file, "Foreign");

        Assert.Equal(120, import.Song.Tempo);
        Assert.Equal(new Note(60, 96, 48, 100 / 127.0), import.Song.Channels[0].Patterns[0].Notes[0]);
    }

    [Fact]
    public void Drums_on_channel_10_become_a_drum_channel_with_a_noise_sound()
    {
        using var file = ForeignFile(96, ("Beat", 9, 36, 0, 24), ("Beat", 9, 38, 96, 24), ("Keys", 0, 64, 0, 96));

        var song = MidiFiles.Import(file, "Mix").Song;

        Assert.Equal(["Beat drums", "Keys"], song.Channels.Select(c => c.Name));
        Assert.Equal(Waveform.Noise, song.Channels[0].Instrument.Waveform);
    }

    [Fact]
    public void Long_notes_stay_long_instead_of_being_cut_at_the_bar_line()
    {
        using var file = ForeignFile(96, ("Pad", 0, 60, 0, 96 * 8)); // two bars long

        var song = MidiFiles.Import(file, "Pad").Song;

        Assert.Equal(2, song.BarCount);
        Assert.Equal(96 * 8, song.Channels[0].Patterns[0].Notes[0].Length);
        Assert.Equal([1, 0], song.Channels[0].Sequence);
    }

    [Fact]
    public void Tempo_changes_and_odd_meters_are_reported()
    {
        var tracks = new List<TrackChunk>
        {
            new(new SetTempoEvent(500_000), new TimeSignatureEvent(6, 8), new SetTempoEvent(400_000) { DeltaTime = 384 }),
            new(new NoteOnEvent((SevenBitNumber)60, (SevenBitNumber)90), new NoteOffEvent((SevenBitNumber)60, (SevenBitNumber)0) { DeltaTime = 96 }),
        };
        using var stream = new MemoryStream();
        new MidiFile(tracks) { TimeDivision = new TicksPerQuarterNoteTimeDivision(96) }.Write(stream, MidiFileFormat.MultiTrack);
        stream.Position = 0;

        var import = MidiFiles.Import(stream, "Odd");

        Assert.Equal(3, import.Song.BeatsPerBar); // 6/8 = three quarter-note beats
        Assert.Contains(import.Warnings, w => w.Contains("tempo"));
        Assert.Contains(import.Warnings, w => w.Contains("6/8"));
    }

    [Fact]
    public void An_empty_file_gives_an_empty_one_bar_song_and_says_so()
    {
        using var file = ForeignFile(96);

        var import = MidiFiles.Import(file, "Empty");

        Assert.Empty(import.Song.Channels);
        Assert.Equal(1, import.Song.BarCount);
        Assert.Contains(import.Warnings, w => w.Contains("no notes"));
    }

    [Fact]
    public void Garbage_is_rejected_with_an_error_not_a_crash()
    {
        using var stream = new MemoryStream("this is not a midi file at all"u8.ToArray());

        Assert.ThrowsAny<Exception>(() => MidiFiles.Import(stream, "Bad"));
    }
}

public class MidiKeyboardTests
{
    [Fact]
    public void Without_midi_support_the_keyboard_says_so_instead_of_crashing()
    {
        using var keyboard = new DryWetMidiKeyboard();

        var names = keyboard.DeviceNames(); // on a machine without MIDI devices or support

        if (names.Count == 0 && keyboard.UnavailableReason is null)
            return; // supported, just nothing plugged in: fine too
        Assert.Empty(names);
        Assert.NotNull(keyboard.UnavailableReason);
        Assert.False(keyboard.Open("Nothing", out string error));
        Assert.NotEmpty(error);
    }
}
