namespace BadBox.Core;

/// <summary>A short original tune so the app makes noise the moment you press Play.</summary>
public static class DemoSong
{
    // The tune is written in sixteenth-note steps; this converts steps to ticks.
    private const int Step = Song.TicksPerBeat / 4;

    public static Song Create()
    {
        var song = new Song { Name = "First Light", Tempo = 132, BarCount = 8, LoopLength = 8 };

        // Chord progression for the 8 bars: Am  F  C  G  Am  F  C  G
        int[] chordOrder = [1, 2, 3, 4, 1, 2, 3, 4];

        // --- Lead: square wave melody -----------------------------------------------------
        var lead = new Channel
        {
            Name = "Lead",
            Instrument = new Instrument
            {
                Waveform = Waveform.Square, Volume = 0.55,
                Envelope = new Envelope { Attack = 0.005, Decay = 0.15, Sustain = 0.6, Release = 0.1 },
            },
            Patterns =
            [
                Notes((69, 0, 2), (72, 2, 2), (76, 4, 2), (74, 6, 2), (72, 8, 4), (69, 12, 2), (67, 14, 2)),
                Notes((69, 0, 2), (72, 2, 2), (76, 4, 2), (79, 6, 2), (81, 8, 6), (79, 14, 2)),
                Notes((77, 0, 4), (76, 4, 2), (74, 6, 2), (72, 8, 2), (71, 10, 2), (69, 12, 4)),
            ],
            Sequence = [1, 2, 1, 3, 1, 2, 1, 3],
        };

        // --- Harmony: off-beat chord stabs on a thin pulse, joins in at bar 5 ----------------
        int[][] triads = [[57, 60, 64], [57, 60, 65], [55, 60, 64], [55, 59, 62]];
        var harmony = new Channel
        {
            Name = "Harmony",
            Instrument = new Instrument
            {
                Waveform = Waveform.Pulse25, Volume = 0.3,
                Envelope = new Envelope { Attack = 0.002, Decay = 0.08, Sustain = 0.4, Release = 0.05 },
            },
            Patterns = [.. triads.Select(Stabs)],
            Sequence = [0, 0, 0, 0, 1, 2, 3, 4],
            Pan = -0.35,
        };

        // --- Bass: triangle, root and octave bouncing on eighth notes ---------------------
        int[] roots = [45, 41, 48, 43];
        var bass = new Channel
        {
            Name = "Bass",
            Instrument = new Instrument
            {
                Waveform = Waveform.Triangle, Volume = 0.9,
                Envelope = new Envelope { Attack = 0.003, Decay = 0.1, Sustain = 0.8, Release = 0.05 },
            },
            Patterns = [.. roots.Select(Bounce)],
            Sequence = chordOrder,
        };

        // --- Drums: noise. Low pitch = thump, mid = snare, high = hat ----------------------
        var drums = new Channel
        {
            Name = "Drums",
            Instrument = new Instrument
            {
                Waveform = Waveform.Noise, Volume = 0.45,
                Envelope = new Envelope { Attack = 0.001, Decay = 0.12, Sustain = 0.0, Release = 0.04 },
            },
            Patterns =
            [
                Notes((36, 0, 1), (84, 2, 1), (60, 4, 2), (84, 6, 1),
                      (36, 8, 1), (84, 10, 1), (60, 12, 2), (84, 14, 1)),
                Notes((36, 0, 1), (84, 2, 1), (60, 4, 2), (84, 6, 1),
                      (36, 8, 1), (36, 10, 1), (60, 12, 1), (60, 13, 1), (60, 14, 1), (60, 15, 1)),
            ],
            Sequence = [1, 1, 1, 2, 1, 1, 1, 2],
            Pan = 0.25,
        };

        song.Channels.AddRange([lead, harmony, bass, drums]);
        song.Normalize();
        return song;
    }

    private static Pattern Notes(params (int Pitch, int Start, int Length)[] notes)
    {
        var pattern = new Pattern();
        foreach (var (pitch, start, length) in notes)
            pattern.Add(new Note(pitch, start * Step, length * Step));
        return pattern;
    }

    private static Pattern Stabs(int[] triad)
    {
        var pattern = new Pattern();
        foreach (int step in (int[])[2, 6, 10, 14])
            foreach (int pitch in triad)
                pattern.Add(new Note(pitch, step * Step, Step));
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
