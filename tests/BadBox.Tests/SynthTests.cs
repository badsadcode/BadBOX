using BadBox.Audio;
using BadBox.Core;

namespace BadBox.Tests;

/// <summary>Phase 2 sound features, checked by measuring the rendered audio.</summary>
public class SynthTests
{
    private const int Rate = 44100;

    /// <summary>One note held for the whole bar (4 s at 60 bpm) with the given instrument, rendered to mono (left).</summary>
    internal static float[] Play(Instrument instrument, int pitch = 69, double seconds = 4)
    {
        var song = AudioTests.OneNote(Waveform.Square, pitch);
        song.Channels[0].Instrument = instrument;
        song.Channels[0].Patterns[0].Notes = [new Note(pitch, 0, (int)(seconds * Song.TicksPerBeat))];
        return AudioTests.Left(SongRenderer.Render(song, Rate));
    }

    /// <summary>
    /// Strength of one frequency in a stretch of audio (Goertzel algorithm), normalised by length.
    /// A Hann window keeps loud nearby frequencies from leaking into the measurement.
    /// </summary>
    internal static double Energy(float[] samples, double frequency, int from = 0, int count = -1)
    {
        if (count < 0)
            count = samples.Length - from;
        double coefficient = 2 * Math.Cos(2 * Math.PI * frequency / Rate);
        double s1 = 0, s2 = 0;
        for (int i = from; i < from + count; i++)
        {
            double window = 0.5 - 0.5 * Math.Cos(2 * Math.PI * (i - from) / (count - 1));
            double s0 = samples[i] * window + coefficient * s1 - s2;
            s2 = s1;
            s1 = s0;
        }
        return Math.Sqrt(Math.Max(0, s1 * s1 + s2 * s2 - coefficient * s1 * s2)) / count;
    }

    /// <summary>Frequency from the exact (interpolated) times of the first and last upward zero crossing.</summary>
    internal static double PreciseFrequency(float[] samples, int from, int count)
    {
        double first = -1, last = -1;
        int crossings = 0;
        for (int i = from + 1; i < from + count; i++)
        {
            if (samples[i - 1] < 0 && samples[i] >= 0)
            {
                double t = i - 1 + samples[i - 1] / (samples[i - 1] - samples[i]);
                if (first < 0) first = t;
                last = t;
                crossings++;
            }
        }
        return (crossings - 1) / ((last - first) / Rate);
    }

    private static Instrument Sustained(Waveform waveform = Waveform.Saw) => new()
    {
        Waveform = waveform,
        Envelope = new Envelope { Attack = 0.001, Decay = 0.001, Sustain = 1, Release = 0.01 },
    };

    private static double Db(double ratio) => 20 * Math.Log10(ratio);

    // ---- Filter ------------------------------------------------------------------------------

    [Fact]
    public void Low_pass_removes_high_harmonics()
    {
        var plain = Play(Sustained(), pitch: 45); // A2 = 110 Hz saw: harmonics every 110 Hz
        var filtered = Sustained();
        filtered.Filter = new FilterSettings { Mode = FilterMode.LowPass, Cutoff = 500, Resonance = 0 };
        var dark = Play(filtered, pitch: 45);

        double highLoss = Db(Energy(dark, 3520, Rate, Rate) / Energy(plain, 3520, Rate, Rate));   // 32nd harmonic
        double lowLoss = Db(Energy(dark, 110, Rate, Rate) / Energy(plain, 110, Rate, Rate));     // fundamental

        Assert.True(highLoss < -30, $"3.5 kHz dropped only {highLoss:0.0} dB");
        Assert.True(lowLoss > -3, $"110 Hz dropped {lowLoss:0.0} dB");
    }

    [Fact]
    public void High_pass_removes_the_bass()
    {
        var plain = Play(Sustained(), pitch: 45);
        var filtered = Sustained();
        filtered.Filter = new FilterSettings { Mode = FilterMode.HighPass, Cutoff = 2000, Resonance = 0 };
        var thin = Play(filtered, pitch: 45);

        Assert.True(Db(Energy(thin, 110, Rate, Rate) / Energy(plain, 110, Rate, Rate)) < -30);
        Assert.True(Db(Energy(thin, 7040, Rate, Rate) / Energy(plain, 7040, Rate, Rate)) > -3);
    }

    [Fact]
    public void Resonance_boosts_the_cutoff_frequency()
    {
        Instrument WithResonance(double resonance)
        {
            var i = Sustained();
            i.Filter = new FilterSettings { Mode = FilterMode.LowPass, Cutoff = 1760, Resonance = resonance };
            return i;
        }

        double gentle = Energy(Play(WithResonance(0), pitch: 45), 1760, Rate, Rate);
        double sharp = Energy(Play(WithResonance(0.9), pitch: 45), 1760, Rate, Rate);

        Assert.True(Db(sharp / gentle) > 12);
    }

    [Fact]
    public void Filter_envelope_makes_the_start_brighter_than_the_end()
    {
        var instrument = Sustained();
        instrument.Filter = new FilterSettings
        {
            Mode = FilterMode.LowPass, Cutoff = 300, EnvelopeAmount = 4,
            Envelope = new Envelope { Attack = 0.001, Decay = 0.2, Sustain = 0, Release = 0.1 },
        };
        var audio = Play(instrument, pitch: 45);

        double early = Energy(audio, 2640, 0, Rate / 20);           // first 50 ms
        double late = Energy(audio, 2640, Rate, Rate / 20);         // after 1 s
        Assert.True(Db(early / late) > 20, $"early/late = {Db(early / late):0.0} dB");
    }

    // ---- FM ----------------------------------------------------------------------------------

    private static Instrument Fm(FmAlgorithm algorithm, double modulatorLevel)
    {
        var instrument = Sustained();
        instrument.Type = InstrumentType.Fm;
        instrument.Fm = new FmSettings
        {
            Algorithm = algorithm,
            Operators = [new() { Ratio = 1, Level = 1 }, new() { Ratio = 1, Level = modulatorLevel }, new(), new()],
        };
        return instrument;
    }

    [Fact]
    public void Fm_carrier_alone_is_a_pure_sine()
    {
        var audio = Play(Fm(FmAlgorithm.Serial, modulatorLevel: 0));

        Assert.InRange(AudioTests.MeasureFrequency(audio, Rate, Rate), 438, 442);
        Assert.True(Db(Energy(audio, 880, Rate, Rate) / Energy(audio, 440, Rate, Rate)) < -50);
    }

    [Fact]
    public void Fm_modulation_adds_overtones()
    {
        var audio = Play(Fm(FmAlgorithm.Serial, modulatorLevel: 0.5));

        // Ratio 1 modulation puts energy on the harmonics of 440 Hz.
        Assert.True(Db(Energy(audio, 880, Rate, Rate) / Energy(audio, 440, Rate, Rate)) > -20);
        Assert.True(Db(Energy(audio, 1320, Rate, Rate) / Energy(audio, 440, Rate, Rate)) > -30);
    }

    [Theory]
    [InlineData(FmAlgorithm.Serial)]
    [InlineData(FmAlgorithm.Branch)]
    [InlineData(FmAlgorithm.TwoPairs)]
    [InlineData(FmAlgorithm.ThreeToOne)]
    [InlineData(FmAlgorithm.OneToThree)]
    [InlineData(FmAlgorithm.Additive)]
    public void Every_fm_algorithm_makes_bounded_sound_even_with_everything_maxed(FmAlgorithm algorithm)
    {
        var instrument = Sustained();
        instrument.Type = InstrumentType.Fm;
        instrument.Volume = 1;
        instrument.Fm = new FmSettings
        {
            Algorithm = algorithm,
            Feedback = 1,
            Operators = [.. Enumerable.Range(0, 4).Select(i => new FmOperator { Ratio = i + 1, Level = 1 })],
        };

        var audio = Play(instrument, seconds: 1);

        Assert.All(audio, s => Assert.True(float.IsFinite(s) && Math.Abs(s) <= 1f));
        Assert.True(AudioTests.Peak(audio) > 0.1f);
    }

    [Fact]
    public void Fm_operator_decay_fades_the_brightness()
    {
        var instrument = Fm(FmAlgorithm.Serial, modulatorLevel: 0.8);
        instrument.Fm.Operators[1].Decay = 0.2;
        var audio = Play(instrument);

        double earlyBright = Energy(audio, 1320, 0, Rate / 20) / Energy(audio, 440, 0, Rate / 20);
        double lateBright = Energy(audio, 1320, 2 * Rate, Rate / 20) / Energy(audio, 440, 2 * Rate, Rate / 20);
        Assert.True(Db(earlyBright / lateBright) > 20);
    }

    // ---- Pitch -------------------------------------------------------------------------------

    [Fact]
    public void Vibrato_swings_the_pitch_by_its_depth()
    {
        var instrument = Sustained(Waveform.Sine);
        instrument.Vibrato = new VibratoSettings { Depth = 100, Rate = 2, Delay = 0 }; // ±1 semitone, 2 Hz

        var audio = Play(instrument);

        // Measure in 50 ms windows across one vibrato cycle.
        var frequencies = Enumerable.Range(0, 10)
            .Select(w => PreciseFrequency(audio, Rate + w * Rate / 20, Rate / 20)).ToList();
        Assert.InRange(frequencies.Max(), 440 * 1.04, 440 * 1.08);  // up to ~466 Hz
        Assert.InRange(frequencies.Min(), 440 / 1.08, 440 / 1.04);  // down to ~415 Hz
    }

    [Fact]
    public void Pitch_envelope_starts_high_and_settles()
    {
        var instrument = Sustained(Waveform.Sine);
        instrument.PitchEnvelope = new PitchEnvelopeSettings { Amount = 12, Decay = 0.5 };

        var audio = Play(instrument);

        Assert.InRange(AudioTests.MeasureFrequency(audio, 0, Rate / 20), 800, 900);         // about an octave up
        Assert.InRange(AudioTests.MeasureFrequency(audio, Rate, Rate / 4), 438, 442);      // back to A4
    }

    [Fact]
    public void Glide_slides_from_the_previous_note()
    {
        var instrument = Sustained(Waveform.Sine);
        instrument.Glide = 0.5;
        var song = AudioTests.OneNote(Waveform.Sine);
        song.Channels[0].Instrument = instrument;
        song.Channels[0].Patterns[0].Notes = [new Note(57, 0, 96), new Note(69, 96, 3 * 96)]; // A3 for 1 s, then A4

        var audio = AudioTests.Left(SongRenderer.Render(song, Rate));

        Assert.InRange(AudioTests.MeasureFrequency(audio, Rate + 200, Rate / 20), 215, 260); // just after: still near 220 Hz
        Assert.InRange(AudioTests.MeasureFrequency(audio, 2 * Rate, Rate / 4), 438, 442);     // arrived at 440 Hz
    }

    [Fact]
    public void Unison_thickens_without_getting_much_louder()
    {
        static double Rms(float[] a) => Math.Sqrt(a.Skip(Rate).Take(Rate).Average(s => (double)s * s));
        var single = Play(Sustained());
        var thick = Sustained();
        thick.Unison = new UnisonSettings { Voices = 4, Spread = 20 };
        var unison = Play(thick);

        Assert.InRange(Rms(unison) / Rms(single), 0.6, 1.5);
        Assert.NotEqual(single.Skip(Rate).Take(1000), unison.Skip(Rate).Take(1000));
    }

    // ---- Waveforms ---------------------------------------------------------------------------

    [Fact]
    public void Custom_wave_plays_the_drawn_shape()
    {
        var instrument = Sustained(Waveform.Custom);
        instrument.Volume = 1;
        instrument.CustomWave = [.. Enumerable.Range(0, Instrument.CustomWaveLength).Select(i => i < 16 ? 1f : -1f)];

        var audio = Play(instrument);

        Assert.InRange(AudioTests.MeasureFrequency(audio, Rate, Rate), 438, 442);
        // A square-ish drawing has strong odd harmonics and almost no even ones.
        Assert.True(Energy(audio, 1320, Rate, Rate) > 10 * Energy(audio, 880, Rate, Rate));
    }

    [Fact]
    public void Metal_noise_sounds_different_from_noise()
    {
        var noise = Play(Sustained(Waveform.Noise), pitch: 60, seconds: 1);
        var metal = Play(Sustained(Waveform.MetalNoise), pitch: 60, seconds: 1);

        Assert.NotEqual(noise.Take(5000), metal.Take(5000));
        int positive = metal.Skip(Rate / 4).Take(Rate / 2).Count(s => s > 0);
        Assert.InRange(positive, Rate / 2 * 0.3, Rate / 2 * 0.7);
    }

    // ---- Effects -----------------------------------------------------------------------------

    [Fact]
    public void Distortion_adds_odd_harmonics_to_a_sine()
    {
        var clean = Sustained(Waveform.Sine);
        var dirty = Sustained(Waveform.Sine);
        dirty.Effects.Distortion = new DistortionSettings { Enabled = true, Drive = 0.6, Mix = 1 };

        double before = Energy(Play(clean), 1320, Rate, Rate);
        double after = Energy(Play(dirty), 1320, Rate, Rate);
        Assert.True(Db(after / before) > 30);
    }

    [Fact]
    public void One_bit_crush_leaves_only_a_few_levels()
    {
        var instrument = Sustained(Waveform.Sine);
        instrument.Effects.Bitcrush = new BitcrushSettings { Enabled = true, Bits = 1, Downsample = 1 };
        var song = AudioTests.OneNote(Waveform.Sine);
        song.Channels[0].Instrument = instrument;
        song.MasterVolume = 1;
        // Measure before the master limiter changes levels: render the channel with the sequencer directly.
        var sequencer = new Sequencer(SongSnapshot.From(song), Rate, loop: false);
        var block = new float[4096];
        sequencer.Read(block);
        sequencer.Read(block);

        var distinct = AudioTests.Left(block).Select(s => MathF.Round(s, 4)).Distinct().Count();
        Assert.InRange(distinct, 1, 3);
    }

    [Fact]
    public void Ping_pong_delay_echoes_on_the_beat_alternating_sides()
    {
        var instrument = Sustained(Waveform.Sine);
        instrument.Envelope = new Envelope { Attack = 0.001, Decay = 0.001, Sustain = 1, Release = 0.005 };
        instrument.Effects.Delay = new DelaySettings { Enabled = true, Beats = 1, Feedback = 0.5, Mix = 1, PingPong = true };
        var song = AudioTests.OneNote(Waveform.Sine);
        song.Tempo = 120; // one beat = 0.5 s
        song.Channels[0].Instrument = instrument;
        song.Channels[0].Patterns[0].Notes = [new Note(69, 0, 12)]; // a short blip (62 ms)

        var stereo = SongRenderer.Render(song, Rate);
        var left = AudioTests.Left(stereo);
        var right = AudioTests.Right(stereo);
        double Window(float[] side, double at) => AudioTests.Peak(side.AsSpan((int)(at * Rate), Rate / 20));

        Assert.True(Window(left, 0.2) < 0.01 && Window(right, 0.2) < 0.01); // silence between blip and echo
        Assert.True(Window(left, 0.51) > 0.05 && Window(right, 0.51) < 0.01); // first echo: left
        Assert.True(Window(right, 1.01) > 0.02 && Window(left, 1.01) < 0.01); // second echo: right
    }

    [Fact]
    public void Reverb_leaves_a_tail_and_export_waits_for_it()
    {
        var dry = Sustained(Waveform.Sine);
        var wet = Sustained(Waveform.Sine);
        wet.Effects.Reverb = new ReverbSettings { Enabled = true, Size = 0.9, Mix = 0.5 };

        var dryAudio = Play(dry, seconds: 0.5);
        var wetAudio = Play(wet, seconds: 0.5);

        Assert.True(wetAudio.Length > dryAudio.Length + Rate / 2);                  // export kept going
        Assert.True(AudioTests.Peak(wetAudio.AsSpan((int)(1.0 * Rate), Rate / 10)) > 0.002f); // tail after the note
        Assert.True(AudioTests.Peak(wetAudio.AsSpan(wetAudio.Length - 1000)) < 0.001f);      // and it did end
    }

    [Fact]
    public void Chorus_makes_left_and_right_differ()
    {
        var instrument = Sustained();
        instrument.Effects.Chorus = new ChorusSettings { Enabled = true, Rate = 1, Depth = 1, Mix = 0.5 };
        var song = AudioTests.OneNote(Waveform.Saw);
        song.Channels[0].Instrument = instrument;

        var stereo = SongRenderer.Render(song, Rate);

        double difference = AudioTests.Left(stereo).Zip(AudioTests.Right(stereo)).Skip(Rate).Take(Rate)
            .Average(p => Math.Abs(p.First - p.Second));
        Assert.True(difference > 0.01);
    }

    // ---- Presets and files -------------------------------------------------------------------

    public static TheoryData<string> PresetNames => [.. BuiltInPresets.All.Select(p => p.Name)];

    [Theory]
    [MemberData(nameof(PresetNames))]
    public void Every_preset_makes_clean_sound(string name)
    {
        var instrument = BuiltInPresets.Get(name)!;
        int pitch = BuiltInPresets.All.First(p => p.Name == name).Category == "Drums" ? 48 : 60;

        var audio = Play(instrument, pitch, seconds: 1);

        Assert.All(audio, s => Assert.True(float.IsFinite(s) && Math.Abs(s) <= 1f));
        Assert.True(AudioTests.Peak(audio) > 0.05f, $"{name} is (nearly) silent");
    }

    [Fact]
    public void Presets_are_fresh_copies()
    {
        BuiltInPresets.Get("Kick")!.Volume = 0.01;

        Assert.NotEqual(0.01, BuiltInPresets.Get("Kick")!.Volume);
    }

    [Fact]
    public void Instrument_json_round_trip_keeps_every_setting()
    {
        foreach (var preset in BuiltInPresets.All)
        {
            string json = SongSerializer.InstrumentToJson(preset.Instrument);
            Assert.Equal(json, SongSerializer.InstrumentToJson(SongSerializer.InstrumentFromJson(json)));
        }
    }

    [Fact]
    public void Version_2_songs_load_with_neutral_new_settings()
    {
        const string v2 = """
            { "formatVersion": 2, "name": "Two", "tempo": 120, "beatsPerBar": 4, "barCount": 1,
              "channels": [ { "name": "A", "instrument": { "waveform": "saw", "volume": 0.5 },
                              "patterns": [], "sequence": [0] } ] }
            """;

        var instrument = SongSerializer.FromJson(v2).Channels[0].Instrument;

        Assert.Equal(InstrumentType.Chip, instrument.Type);
        Assert.Equal(FilterMode.Off, instrument.Filter.Mode);
        Assert.False(instrument.Effects.AnyEnabled);
        Assert.Equal(1, instrument.Unison.Voices);
        Assert.Equal(0, instrument.Vibrato.Depth);
    }

    [Fact]
    public void Snapshot_instruments_are_unaffected_by_later_edits()
    {
        var song = DemoSong.Create();
        var snapshot = SongSnapshot.From(song);

        song.Channels[0].Instrument.Filter.Cutoff = 123;
        song.Channels[0].Instrument.CustomWave[0] = 0.5f;

        Assert.NotEqual(123, snapshot.Channels[0].Instrument.Filter.Cutoff);
        Assert.NotEqual(0.5f, snapshot.Channels[0].Instrument.CustomWave[0]);
    }

    [Fact]
    public void A_heavy_song_still_renders_much_faster_than_real_time()
    {
        // A fixed workload: 4 channels, whatever the demo song grows into (it went from 4 to 6 channels once,
        // which quietly made this test 50% heavier and flaky).
        var song = DemoSong.Create();
        song.Channels.RemoveRange(4, song.Channels.Count - 4);
        foreach (var channel in song.Channels)
        {
            var e = channel.Instrument.Effects;
            e.Chorus.Enabled = e.Delay.Enabled = e.Reverb.Enabled = e.Distortion.Enabled = true;
            channel.Instrument.Unison.Voices = 4;
            channel.Instrument.Filter.Mode = FilterMode.LowPass;
        }
        SongRenderer.Render(song, Rate); // warm up (JIT)

        var timer = System.Diagnostics.Stopwatch.StartNew();
        var audio = SongRenderer.Render(song, Rate);
        double speed = audio.Length / 2.0 / Rate / timer.Elapsed.TotalSeconds;

        Assert.True(speed > 5, $"only {speed:0.0}x real time");
    }
}
