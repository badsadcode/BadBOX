namespace BadBox.Core;

/// <summary>A short original tune so the app makes noise the moment you press Play. Built from the built-in presets.</summary>
public static class DemoSong
{
    // The tune is written in sixteenth-note steps; this converts steps to ticks.
    private const int Step = Song.TicksPerBeat / 4;

    public static Song Create()
    {
        var song = new Song { Name = "First Light", Tempo = 132, BarCount = 8, LoopLength = 8 };

        // Chord progression for the 8 bars: Am  F  C  G  Am  F  C  G
        int[] chordOrder = [1, 2, 3, 4, 1, 2, 3, 4];

        // --- Lead: square wave with vibrato and a dotted-eighth echo ----------------------
        var lead = new Channel
        {
            Name = "Lead",
            Instrument = Preset("Square Lead", volume: 0.55),
            Patterns =
            [
                Notes((69, 0, 2), (72, 2, 2), (76, 4, 2), (74, 6, 2), (72, 8, 4), (69, 12, 2), (67, 14, 2)),
                Notes((69, 0, 2), (72, 2, 2), (76, 4, 2), (79, 6, 2), (81, 8, 6), (79, 14, 2)),
                Notes((77, 0, 4), (76, 4, 2), (74, 6, 2), (72, 8, 2), (71, 10, 2), (69, 12, 4)),
            ],
            Sequence = [1, 2, 1, 3, 1, 2, 1, 3],
        };

        // --- Harmony: a slow, wide pad holding each chord; joins in at bar 5 ----------------
        int[][] triads = [[57, 60, 64], [57, 60, 65], [55, 60, 64], [55, 59, 62]];
        var harmony = new Channel
        {
            Name = "Harmony",
            Instrument = Preset("Soft Pad", volume: 0.45),
            Patterns = [.. triads.Select(Chord)],
            Sequence = [0, 0, 0, 0, 1, 2, 3, 4],
            Pan = -0.3,
        };

        // --- Bass: FM bass, root and octave bouncing on eighth notes ------------------------
        int[] roots = [45, 41, 48, 43];
        var bass = new Channel
        {
            Name = "Bass",
            Instrument = Preset("FM Bass", volume: 0.8),
            Patterns = [.. roots.Select(Bounce)],
            Sequence = chordOrder,
        };

        // --- Drums: one channel per drum, like a real kit ------------------------------------
        var hats = new Channel
        {
            Name = "Hats",
            Instrument = Preset("Closed Hat"),
            Patterns =
            [
                Notes([.. Enumerable.Range(0, 8).Select(i => (72, i * 2, 1))]),
                Notes([.. Enumerable.Range(0, 7).Select(i => (72, i * 2, 1)), (72, 14, 1), (72, 15, 1)]),
            ],
            Sequence = [1, 1, 1, 2, 1, 1, 1, 2],
            Pan = 0.3,
            Volume = 0.6,
        };
        var kick = new Channel
        {
            Name = "Kick",
            Instrument = Preset("Kick"),
            Patterns =
            [
                Notes((36, 0, 2), (36, 8, 2)),
                Notes((36, 0, 2), (36, 8, 2), (36, 10, 2)),
            ],
            Sequence = [1, 1, 1, 2, 1, 1, 1, 2],
        };
        var snare = new Channel
        {
            Name = "Snare",
            Instrument = Preset("Snare"),
            Patterns =
            [
                Notes((64, 4, 2), (64, 12, 2)),
                Notes((64, 4, 2), (64, 12, 1), (64, 13, 1), (64, 14, 1), (64, 15, 1)), // fill
            ],
            Sequence = [1, 1, 1, 2, 1, 1, 1, 2],
            Pan = -0.1,
            Volume = 0.7,
        };

        song.Channels.AddRange([lead, harmony, bass, hats, kick, snare]);
        song.Normalize();
        return song;
    }

    private static Instrument Preset(string name, double? volume = null)
    {
        var instrument = BuiltInPresets.Get(name) ?? throw new InvalidOperationException($"Missing preset {name}");
        if (volume is { } v)
            instrument.Volume = v;
        return instrument;
    }

    private static Pattern Notes(params (int Pitch, int Start, int Length)[] notes)
    {
        var pattern = new Pattern();
        foreach (var (pitch, start, length) in notes)
            pattern.Add(new Note(pitch, start * Step, length * Step));
        return pattern;
    }

    private static Pattern Chord(int[] triad)
    {
        var pattern = new Pattern();
        foreach (int pitch in triad)
            pattern.Add(new Note(pitch, 0, 16 * Step));
        return pattern;
    }

    private static Pattern Bounce(int root)
    {
        var pattern = new Pattern();
        for (int step = 0; step < 16; step += 2)
            pattern.Add(new Note(step % 4 == 0 ? root : root + 12, step * Step, 2 * Step));
        return pattern;
    }
}
