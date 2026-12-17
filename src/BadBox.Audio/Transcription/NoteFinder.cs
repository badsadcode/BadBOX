using BadBox.Core;

namespace BadBox.Audio.Transcription;

/// <summary>A note found in a recording. Times are seconds from the start of the recording.</summary>
/// <param name="RawPitch">The sung pitch as a fractional MIDI note, after tuning correction (before rounding).</param>
public sealed record FoundNote(double Start, double Duration, int Pitch, double RawPitch, double Velocity)
{
    public double End => Start + Duration;
}

public sealed record TranscriptionOptions
{
    /// <summary>Round each note to the nearest note of this scale (Chromatic = plain rounding).</summary>
    public ScaleType Scale { get; init; } = ScaleType.Chromatic;
    public int Key { get; init; }

    /// <summary>Most people hum slightly sharp or flat throughout; measure that and compensate.</summary>
    public bool CorrectTuning { get; init; } = true;

    /// <summary>Shorter blips are dropped (slides between notes, consonants).</summary>
    public double MinNoteSeconds { get; init; } = 0.06;
}

public sealed record Transcription(IReadOnlyList<FoundNote> Notes, double TuningOffsetCents, IReadOnlyList<PitchFrame> Frames);

/// <summary>
/// Turns a pitch curve (from <see cref="PitchTracker"/>) into notes, the way a musician would write down a hummed
/// melody: ignoring wobble and the scoop at the start of notes, splitting where the pitch jumps or where the
/// voice dips between syllables ("da-da-da" on one pitch is three notes), then rounding to the nearest note.
/// </summary>
public static class NoteFinder
{
    private const int GapFillFrames = 2;          // unvoiced blips up to 20 ms inside a note are bridged
    private const int PitchChangeFrames = 3;      // a new pitch must hold 30 ms to start a new note
    private const double PitchChangeSemitones = 0.6;
    private const double DipRatio = 0.55;         // a syllable break: loudness drops below 55% of both sides
    private const int DipReach = 12;              // ...compared with the loudest point within 120 ms either side

    public static Transcription Find(IReadOnlyList<PitchFrame> frames, TranscriptionOptions? options = null)
    {
        options ??= new TranscriptionOptions();
        if (frames.Count == 0)
            return new Transcription([], 0, frames);

        double maxLoudness = frames.Max(f => f.Loudness);
        double floor = maxLoudness * 0.03; // about -30 dB: quieter than that is background
        int n = frames.Count;
        var voiced = new bool[n];
        var pitch = new double[n];
        for (int i = 0; i < n; i++)
        {
            voiced[i] = frames[i].IsVoiced && frames[i].Loudness > floor;
            pitch[i] = voiced[i] ? frames[i].MidiPitch : double.NaN;
        }

        FixOctaveSlips(pitch, voiced);
        pitch = MedianFilter(pitch, voiced, radius: 2);
        FillShortGaps(pitch, voiced);
        var loudness = Smooth([.. frames.Select(f => f.Loudness)], radius: 1);

        // Segment each voiced run into notes.
        var segments = new List<(int From, int To, bool StartsWithOnset)>();
        for (int i = 0; i < n;)
        {
            if (!voiced[i]) { i++; continue; }
            int runStart = i;
            while (i < n && voiced[i]) i++;
            SplitRun(runStart, i, pitch, loudness, segments);
        }

        // Measure each segment; drop blips.
        double hop = n > 1 ? frames[1].Time - frames[0].Time : PitchTracker.HopSeconds;
        var raw = new List<(double Start, double Duration, double Pitch, double Loudness, bool Onset)>();
        foreach (var (from, to, onset) in segments)
        {
            double duration = (to - from) * hop;
            if (duration < options.MinNoteSeconds)
                continue;
            raw.Add((frames[from].Time - hop / 2, duration, SteadyPitch(pitch, from, to), Median(loudness, from, to), onset));
        }

        double offset = options.CorrectTuning && raw.Count >= 3 ? TuningOffset(raw.Select(r => (r.Pitch, r.Duration))) : 0;
        double loudest = raw.Count == 0 ? 1 : raw.Max(r => r.Loudness);

        var notes = new List<FoundNote>();
        foreach (var r in raw)
        {
            double corrected = r.Pitch - offset;
            int rounded = Snap(corrected, options);
            // Velocity from loudness relative to the loudest note: 0 dB → 1, -24 dB or quieter → 0.4.
            double db = 20 * Math.Log10(Math.Max(r.Loudness, 1e-9) / loudest);
            double velocity = Math.Round(Math.Clamp(1 + db / 40, 0.4, 1), 2);

            // A pitch split that ended up on the same note as the previous one was just wobble: join them.
            if (notes.Count > 0 && !r.Onset && notes[^1].Pitch == rounded && r.Start - notes[^1].End < 0.04)
            {
                var previous = notes[^1];
                notes[^1] = previous with { Duration = r.Start + r.Duration - previous.Start };
                continue;
            }
            notes.Add(new FoundNote(r.Start, r.Duration, rounded, corrected, velocity));
        }
        return new Transcription(notes, Math.Round(offset * 100), frames);
    }

    /// <summary>Splits one voiced stretch at syllable dips and at lasting pitch changes.</summary>
    private static void SplitRun(int start, int end, double[] pitch, double[] loudness, List<(int, int, bool)> segments)
    {
        var boundaries = new SortedDictionary<int, bool> { [start] = true }; // frame → is a loudness onset
        for (int i = start + 1; i < end - 1; i++)
        {
            if (loudness[i] > loudness[i - 1] || loudness[i] > loudness[i + 1])
                continue; // not a local minimum
            double left = Max(loudness, Math.Max(start, i - DipReach), i);
            double right = Max(loudness, i, Math.Min(end, i + DipReach + 1));
            if (loudness[i] < DipRatio * Math.Min(left, right))
                boundaries[i] = true;
        }

        // Pitch changes: compare with the median pitch of the current note so far.
        var current = new List<double> { pitch[start] };
        for (int i = start + 1; i < end; i++)
        {
            if (boundaries.ContainsKey(i))
            {
                current = [pitch[i]];
                continue;
            }
            double reference = MedianOf(current);
            bool moved = true;
            for (int k = i; k < Math.Min(end, i + PitchChangeFrames); k++)
                moved &= Math.Abs(pitch[k] - reference) > PitchChangeSemitones;
            if (moved && i + PitchChangeFrames <= end)
            {
                boundaries.TryAdd(i, false);
                current = [pitch[i]];
            }
            else
                current.Add(pitch[i]);
        }

        var points = boundaries.Keys.ToList();
        for (int b = 0; b < points.Count; b++)
            segments.Add((points[b], b + 1 < points.Count ? points[b + 1] : end, boundaries[points[b]]));
    }

    /// <summary>The note's pitch from its steady part: skips the scoop at the start and the fall at the end.</summary>
    private static double SteadyPitch(double[] pitch, int from, int to)
    {
        int length = to - from;
        if (length >= 6)
        {
            from += length * 3 / 10;
            to -= length / 10;
        }
        return Median(pitch, from, to);
    }

    /// <summary>
    /// The singer's overall tuning: the duration-weighted average of how far notes sit from the nearest semitone,
    /// as an angle (so +0.45 and -0.45 count as close, not as opposites).
    /// </summary>
    private static double TuningOffset(IEnumerable<(double Pitch, double Weight)> notes)
    {
        double x = 0, y = 0;
        foreach (var (p, w) in notes)
        {
            x += w * Math.Cos(2 * Math.PI * p);
            y += w * Math.Sin(2 * Math.PI * p);
        }
        return Math.Atan2(y, x) / (2 * Math.PI); // -0.5..0.5 semitones
    }

    private static int Snap(double pitch, TranscriptionOptions options)
    {
        int nearest = (int)Math.Round(pitch);
        if (options.Scale == ScaleType.Chromatic)
            return nearest;
        int best = nearest;
        double bestDistance = double.MaxValue;
        for (int candidate = nearest - 2; candidate <= nearest + 2; candidate++)
        {
            double distance = Math.Abs(candidate - pitch);
            if (Scales.Contains(options.Scale, options.Key, candidate) && distance < bestDistance)
                (best, bestDistance) = (candidate, distance);
        }
        return best;
    }

    /// <summary>Single frames an octave off their neighbours are the classic pitch-tracker slip: move them back.</summary>
    private static void FixOctaveSlips(double[] pitch, bool[] voiced)
    {
        for (int i = 0; i < pitch.Length; i++)
        {
            if (!voiced[i])
                continue;
            var neighbours = new List<double>();
            for (int k = Math.Max(0, i - 5); k <= Math.Min(pitch.Length - 1, i + 5); k++)
                if (k != i && voiced[k])
                    neighbours.Add(pitch[k]);
            if (neighbours.Count < 3)
                continue;
            double difference = pitch[i] - MedianOf(neighbours);
            if (Math.Abs(Math.Abs(difference) - 12) < 1.5)
                pitch[i] -= 12 * Math.Sign(difference);
        }
    }

    private static void FillShortGaps(double[] pitch, bool[] voiced)
    {
        for (int i = 1; i < voiced.Length; i++)
        {
            if (voiced[i] || !voiced[i - 1])
                continue;
            int end = i;
            while (end < voiced.Length && !voiced[end]) end++;
            if (end < voiced.Length && end - i <= GapFillFrames && Math.Abs(pitch[i - 1] - pitch[end]) < 1)
                for (int k = i; k < end; k++)
                {
                    voiced[k] = true;
                    pitch[k] = (pitch[i - 1] + pitch[end]) / 2;
                }
            i = end;
        }
    }

    private static double[] MedianFilter(double[] values, bool[] use, int radius)
    {
        var result = (double[])values.Clone();
        for (int i = 0; i < values.Length; i++)
        {
            if (!use[i])
                continue;
            var window = new List<double>();
            for (int k = Math.Max(0, i - radius); k <= Math.Min(values.Length - 1, i + radius); k++)
                if (use[k])
                    window.Add(values[k]);
            result[i] = MedianOf(window);
        }
        return result;
    }

    private static double[] Smooth(double[] values, int radius)
    {
        var result = new double[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            int from = Math.Max(0, i - radius), to = Math.Min(values.Length - 1, i + radius);
            double sum = 0;
            for (int k = from; k <= to; k++) sum += values[k];
            result[i] = sum / (to - from + 1);
        }
        return result;
    }

    private static double Max(double[] values, int from, int to)
    {
        double max = 0;
        for (int i = from; i < to; i++) max = Math.Max(max, values[i]);
        return max;
    }

    private static double Median(double[] values, int from, int to) => MedianOf([.. values[from..to].Where(v => !double.IsNaN(v))]);

    private static double MedianOf(List<double> values)
    {
        if (values.Count == 0)
            return double.NaN;
        values.Sort();
        int middle = values.Count / 2;
        return values.Count % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2;
    }
}
