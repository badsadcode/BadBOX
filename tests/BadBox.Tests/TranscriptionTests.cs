using BadBox.Audio;
using BadBox.Audio.Transcription;
using BadBox.Core;
using Xunit.Abstractions;

namespace BadBox.Tests;

/// <summary>
/// Hum-to-notes, tested with synthetic voices where the right answer is known. Real humming is messier;
/// these voices copy its main habits: harmonics, vibrato, scooping into notes, being slightly out of tune,
/// breath noise, syllable dips and slides.
/// </summary>
public class TranscriptionTests(ITestOutputHelper output)
{
    private const int Rate = 44100;

    private sealed record Sung(int Pitch, double Start, double Duration, double Level = 0.5, double Cents = 0);

    /// <summary>Renders a voice singing the given notes.</summary>
    private static float[] Voice(IReadOnlyList<Sung> notes, double tuningCents = 0, double vibratoCents = 30,
        bool scoop = true, double noise = 0.01, int harmonics = 6, double secondHarmonicBoost = 1, double dipTo = 0,
        bool slides = false, int rate = Rate)
    {
        double total = notes.Max(n => n.Start + n.Duration) + 0.3;
        var samples = new float[(int)(total * rate)];
        var random = new Random(7);
        double phase = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            double t = (double)i / rate;
            var note = notes.FirstOrDefault(n => t >= n.Start && t < n.Start + n.Duration);
            float sample = (float)((random.NextDouble() * 2 - 1) * noise);
            if (note is not null)
            {
                double inNote = t - note.Start, left = note.Start + note.Duration - t;
                double cents = tuningCents + note.Cents
                    + vibratoCents * Math.Clamp((inNote - 0.12) / 0.1, 0, 1) * Math.Sin(2 * Math.PI * 5.5 * t);
                if (scoop)
                    cents -= 80 * Math.Max(0, 1 - inNote / 0.06);           // start a bit flat, glide up
                double pitch = note.Pitch;
                var next = notes.FirstOrDefault(n => Math.Abs(n.Start - (note.Start + note.Duration)) < 1e-9);
                if (slides && next is not null && left < 0.05)
                    pitch += (next.Pitch - note.Pitch) * (1 - left / 0.05);  // slide into the next note
                double frequency = 440 * Math.Pow(2, (pitch - 69 + cents / 100) / 12);
                phase += frequency / rate;
                double envelope = Math.Min(1, Math.Min(inNote / 0.02, left / 0.03));
                if (dipTo > 0)
                    envelope = Math.Max(envelope, dipTo); // notes run into each other: only a dip, never silence
                double voice = 0;
                for (int k = 1; k <= harmonics; k++)
                    voice += Math.Sin(2 * Math.PI * k * phase) / k * (k == 2 ? secondHarmonicBoost : 1);
                sample += (float)(note.Level * envelope * voice * 0.5);
            }
            samples[i] = sample;
        }
        return samples;
    }

    private static Transcription Transcribe(float[] samples, TranscriptionOptions? options = null, int rate = Rate) =>
        NoteFinder.Find(PitchTracker.Track(new MonoAudio(samples, rate)), options);

    /// <summary>A melody: notes of the given pitches, each 0.3 s with a 0.05 s gap.</summary>
    private static List<Sung> Melody(params int[] pitches) =>
        [.. pitches.Select((p, i) => new Sung(p, 0.2 + i * 0.35, 0.3))];

    private void Report(string name, IReadOnlyList<Sung> expected, Transcription found)
    {
        int right = expected.Zip(found.Notes).Count(p => p.First.Pitch == p.Second.Pitch);
        output.WriteLine($"{name}: {found.Notes.Count}/{expected.Count} notes, {right} right pitch, tuning offset {found.TuningOffsetCents:+0;-0} ct");
    }

    private static void AssertMatches(IReadOnlyList<Sung> expected, Transcription found, double timing = 0.05)
    {
        Assert.Equal(expected.Select(n => n.Pitch), found.Notes.Select(n => n.Pitch));
        foreach (var (sung, note) in expected.Zip(found.Notes))
        {
            Assert.InRange(note.Start, sung.Start - timing, sung.Start + timing);
            Assert.InRange(note.Duration, sung.Duration * 0.6, sung.Duration + timing);
        }
    }

    [Fact]
    public void Clean_tones_come_out_exactly()
    {
        var melody = Melody(60, 62, 64, 65, 67, 69, 71, 72);
        var found = Transcribe(Voice(melody, vibratoCents: 0, scoop: false, noise: 0, harmonics: 1));

        AssertMatches(melody, found);
    }

    [Fact]
    public void A_realistic_hummed_melody_with_vibrato_scoops_and_bad_tuning()
    {
        var melody = Melody(57, 60, 64, 62, 60, 59, 57, 55, 57, 64, 62, 60);
        var found = Transcribe(Voice(melody, tuningCents: 35, noise: 0.015));
        Report("hummed melody", melody, found);

        AssertMatches(melody, found);
        Assert.InRange(found.TuningOffsetCents, 25, 45); // it noticed the singer is ~35 cents sharp
    }

    [Fact]
    public void Tuning_correction_rescues_a_sharp_singer_whose_notes_drift()
    {
        // About 45 cents sharp overall, and each note drifts a little: +10, -12, +8, -5 cents. Plain rounding tips the
        // notes that drift up over the halfway point to the next semitone; measuring the singer's tuning first fixes it.
        // (Beyond ±50 cents "out of tune" can't be told from "in another key", so that's the limit of the correction.)
        double[] drift = [10, -12, 8, -5];
        var melody = Melody(60, 62, 64, 65).Select((n, i) => n with { Cents = drift[i] }).ToList();
        var voice = Voice(melody, tuningCents: 45, vibratoCents: 0, scoop: false);

        var corrected = Transcribe(voice);
        var uncorrected = Transcribe(voice, new TranscriptionOptions { CorrectTuning = false });

        Assert.Equal([60, 62, 64, 65], corrected.Notes.Select(n => n.Pitch));
        Assert.Equal([61, 62, 65, 65], uncorrected.Notes.Select(n => n.Pitch));
    }

    [Fact]
    public void Repeated_syllables_on_one_pitch_are_separate_notes()
    {
        // "da da da da" without full silence in between: only the loudness dips.
        var notes = Enumerable.Range(0, 4).Select(i => new Sung(64, 0.2 + i * 0.25, 0.25)).ToList();
        var found = Transcribe(Voice(notes, dipTo: 0.15, vibratoCents: 0, scoop: false));

        Assert.Equal([64, 64, 64, 64], found.Notes.Select(n => n.Pitch));
    }

    [Fact]
    public void Legato_with_slides_between_notes()
    {
        // No gaps at all: each note slides into the next.
        double t = 0.2;
        var notes = new List<Sung>();
        foreach (int p in (int[])[60, 64, 67, 64, 60])
        {
            notes.Add(new Sung(p, t, 0.35));
            t += 0.35;
        }
        var found = Transcribe(Voice(notes, dipTo: 1, slides: true));
        Report("legato", notes, found);

        Assert.Equal([60, 64, 67, 64, 60], found.Notes.Select(n => n.Pitch));
    }

    [Fact]
    public void A_strong_second_harmonic_does_not_fool_it_into_the_wrong_octave()
    {
        var melody = Melody(52, 55, 57);
        var found = Transcribe(Voice(melody, secondHarmonicBoost: 4, vibratoCents: 0));

        Assert.Equal([52, 55, 57], found.Notes.Select(n => n.Pitch));
    }

    [Theory]
    [InlineData(43, "low male voice (G2, 98 Hz)")]
    [InlineData(91, "whistling (G6, 1568 Hz)")]
    public void Low_voices_and_whistling_are_in_range(int pitch, string what)
    {
        var melody = Melody(pitch, pitch + 2, pitch);
        var found = Transcribe(Voice(melody, harmonics: pitch > 80 ? 1 : 6, vibratoCents: 10));

        int[] expected = [pitch, pitch + 2, pitch];
        Assert.True(expected.SequenceEqual(found.Notes.Select(n => n.Pitch)),
            $"{what}: got {string.Join(",", found.Notes.Select(n => n.Pitch))}");
    }

    [Fact]
    public void Noise_and_silence_give_no_notes()
    {
        var noise = new float[Rate * 2];
        var random = new Random(1);
        for (int i = Rate / 2; i < noise.Length; i++)
            noise[i] = (float)(random.NextDouble() * 2 - 1) * 0.3f;

        Assert.Empty(Transcribe(noise).Notes);
    }

    [Fact]
    public void Snapping_to_the_scale_picks_the_nearest_note_that_fits()
    {
        // One note sung as E + 40 cents. Plain rounding: E (64). C minor has no E: nearest fitting note is F (65).
        var melody = Melody(64);
        var voice = Voice(melody, tuningCents: 40, vibratoCents: 0, scoop: false);

        Assert.Equal(64, Transcribe(voice).Notes.Single().Pitch);
        Assert.Equal(65, Transcribe(voice, new TranscriptionOptions { Scale = ScaleType.Minor, Key = 0 }).Notes.Single().Pitch);
    }

    [Fact]
    public void Louder_notes_get_higher_velocity()
    {
        var melody = new List<Sung> { new(60, 0.2, 0.3, Level: 0.6), new(62, 0.6, 0.3, Level: 0.15) };

        var notes = Transcribe(Voice(melody)).Notes;

        Assert.Equal(1.0, notes[0].Velocity);
        Assert.InRange(notes[1].Velocity, 0.4, 0.8);
    }

    [Fact]
    public void Analysis_is_quick()
    {
        var melody = Enumerable.Range(0, 80).Select(i => new Sung(55 + i % 12, 0.2 + i * 0.35, 0.3)).ToList(); // ~28 s
        var voice = Voice(melody);

        var timer = System.Diagnostics.Stopwatch.StartNew();
        var found = Transcribe(voice);
        output.WriteLine($"{voice.Length / (double)Rate:0} s of audio analysed in {timer.ElapsedMilliseconds} ms");

        Assert.Equal(80, found.Notes.Count);
        Assert.True(timer.Elapsed.TotalSeconds < 5);
    }
}

public class WavReaderTests
{
    private static MonoAudio RoundTrip(float[] stereo, WavFormat format, int rate = 44100)
    {
        using var stream = new MemoryStream();
        WavWriter.Write(stream, stereo, rate, 2, format);
        stream.Position = 0;
        return WavReader.Read(stream);
    }

    [Theory]
    [InlineData(WavFormat.Pcm16, 1e-4)]
    [InlineData(WavFormat.Pcm24, 1e-6)]
    [InlineData(WavFormat.Float32, 0)]
    public void Reads_what_badbox_writes_mixed_to_mono(WavFormat format, double tolerance)
    {
        float[] stereo = [0.5f, -0.5f, 0.25f, 0.75f, -1f, -1f];

        var audio = RoundTrip(stereo, format, rate: 48000);

        Assert.Equal(48000, audio.SampleRate);
        Assert.Equal(3, audio.Samples.Length);
        Assert.Equal(0, audio.Samples[0], tolerance);
        Assert.Equal(0.5, audio.Samples[1], tolerance);
        Assert.Equal(-1, audio.Samples[2], tolerance + 1e-4);
    }

    private static byte[] Header(int format, int channels, int rate, int bits, byte[] data, int dataSizeField = -1, bool extensible = false)
    {
        using var s = new MemoryStream();
        using var w = new BinaryWriter(s);
        int fmtSize = extensible ? 40 : 16;
        w.Write("RIFF"u8); w.Write(4 + 8 + fmtSize + 8 + data.Length); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(fmtSize);
        w.Write((short)(extensible ? 0xFFFE : format)); w.Write((short)channels); w.Write(rate);
        w.Write(rate * channels * bits / 8); w.Write((short)(channels * bits / 8)); w.Write((short)bits);
        if (extensible)
        {
            w.Write((short)22); w.Write((short)bits); w.Write(3); // cbSize, valid bits, channel mask
            w.Write((short)format); w.Write(new byte[14]);         // sub-format GUID: first two bytes = format
        }
        w.Write("LIST"u8); w.Write(4); w.Write("INFO"u8);          // an extra chunk to skip over
        w.Write("data"u8); w.Write(dataSizeField >= 0 ? dataSizeField : data.Length); w.Write(data);
        return s.ToArray();
    }

    [Fact]
    public void Reads_8_bit_unsigned()
    {
        var audio = WavReader.Read(new MemoryStream(Header(1, 1, 8000, 8, [128, 255, 0])));
        Assert.Equal([0f, 127 / 128f, -1f], audio.Samples);
    }

    [Fact]
    public void Reads_the_extensible_header_variant()
    {
        var audio = WavReader.Read(new MemoryStream(Header(1, 1, 22050, 16, [0x00, 0x40, 0x00, 0xC0], extensible: true)));
        Assert.Equal([0.5f, -0.5f], audio.Samples);
        Assert.Equal(22050, audio.SampleRate);
    }

    [Fact]
    public void A_wrong_data_size_from_an_interrupted_recording_is_tolerated()
    {
        var audio = WavReader.Read(new MemoryStream(Header(1, 1, 8000, 16, [0x00, 0x40, 0x00, 0x40], dataSizeField: 0)));
        Assert.Equal(2, audio.Samples.Length);
    }

    [Fact]
    public void Not_a_wav_or_unsupported_encoding_gives_a_clear_error()
    {
        Assert.Throws<InvalidDataException>(() => WavReader.Read(new MemoryStream("hello"u8.ToArray())));
        var error = Assert.Throws<InvalidDataException>(() => WavReader.Read(new MemoryStream(Header(2, 1, 8000, 4, [0, 0])))); // ADPCM
        Assert.Contains("Unsupported", error.Message);
    }
}

public class MicrophoneTests
{
    [Fact]
    public void Without_a_microphone_it_explains_instead_of_crashing()
    {
        using var microphone = new BadBox.Audio.OpenAL.OpenAlMicrophone();

        bool started = microphone.Start(out string error);

        if (started) // a machine with a microphone: just make sure stopping works
        {
            Assert.True(microphone.IsRecording);
            Assert.Equal(BadBox.Audio.OpenAL.OpenAlMicrophone.SampleRate, microphone.Stop().SampleRate);
            return;
        }
        Assert.False(microphone.IsRecording);
        Assert.False(string.IsNullOrWhiteSpace(error));
        Assert.Empty(microphone.Stop().Samples);
    }
}
