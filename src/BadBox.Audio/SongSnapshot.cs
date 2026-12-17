using System.Collections.Immutable;
using BadBox.Core;

namespace BadBox.Audio;

/// <summary>An instrument's settings, frozen. Voices are built from these.</summary>
public sealed record InstrumentSettings(
    Waveform Waveform, double Attack, double Decay, double Sustain, double Release, double Volume, double Detune)
{
    public static InstrumentSettings From(Instrument instrument) => new(
        instrument.Waveform,
        instrument.Envelope.Attack, instrument.Envelope.Decay, instrument.Envelope.Sustain, instrument.Envelope.Release,
        instrument.Volume, instrument.Detune);
}

/// <summary>One channel of a <see cref="SongSnapshot"/>.</summary>
public sealed class ChannelSnapshot
{
    public required int Id { get; init; }
    public required float Volume { get; init; }
    public required float Pan { get; init; }

    /// <summary>False when muted, or when another channel is soloed and this one isn't.</summary>
    public required bool Audible { get; init; }
    public required InstrumentSettings Instrument { get; init; }

    /// <summary>Index 0 is pattern number 1.</summary>
    public required ImmutableArray<Note>[] Patterns { get; init; }
    public required int[] Sequence { get; init; }

    public ImmutableArray<Note> NotesAt(int bar)
    {
        if ((uint)bar >= (uint)Sequence.Length)
            return ImmutableArray<Note>.Empty;
        int number = Sequence[bar];
        return number >= 1 && number <= Patterns.Length ? Patterns[number - 1] : ImmutableArray<Note>.Empty;
    }
}

/// <summary>
/// A frozen, read-only copy of a <see cref="Song"/> for the audio thread.
/// </summary>
/// <remarks>
/// Why: the UI edits the song all the time (adding channels, resizing the song…). If the audio thread
/// read those live objects it could see half-finished edits and crash. Instead, after each edit the UI
/// builds a snapshot and hands it over; the audio thread switches to it between blocks. Snapshots are
/// cheap because note lists are already immutable and are shared, not copied.
/// </remarks>
public sealed class SongSnapshot
{
    public required double Tempo { get; init; }
    public required int TicksPerBar { get; init; }
    public required int BarCount { get; init; }
    public required int LoopStart { get; init; }
    public required int LoopEnd { get; init; }
    public required float MasterVolume { get; init; }
    public required ChannelSnapshot[] Channels { get; init; }

    public int TotalTicks => TicksPerBar * BarCount;

    public double SamplesPerTick(int sampleRate) => sampleRate * 60.0 / (Tempo * Song.TicksPerBeat);

    /// <summary>Must be called on the thread that edits the song (the UI thread).</summary>
    public static SongSnapshot From(Song song)
    {
        bool anySolo = song.Channels.Any(c => c.Solo);
        return new SongSnapshot
        {
            Tempo = song.Tempo,
            TicksPerBar = song.TicksPerBar,
            BarCount = song.BarCount,
            LoopStart = song.LoopStart,
            LoopEnd = song.LoopEnd,
            MasterVolume = (float)song.MasterVolume,
            Channels = [.. song.Channels.Select(c => new ChannelSnapshot
            {
                Id = c.Id,
                Volume = (float)c.Volume,
                Pan = (float)c.Pan,
                Audible = !c.Muted && (!anySolo || c.Solo),
                Instrument = InstrumentSettings.From(c.Instrument),
                Patterns = [.. c.Patterns.Select(p => p.Notes)],
                Sequence = (int[])c.Sequence.Clone(),
            })],
        };
    }
}
