using System.Collections.ObjectModel;
using BadBox.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadBox.App.ViewModels;

public enum EditorTab { Sound, Pitch, Envelope, Filter, Effects }

/// <summary>
/// The side panel for the selected channel: its mixer settings and its whole instrument, in tabs.
/// Every change is undoable; dragging a slider for a moment counts as one undo step.
/// </summary>
/// <remarks>
/// There is one instance for the whole window; <see cref="ShowChannel"/> points it at another channel.
/// (Replacing the instance made controls write the old channel's values into the new one while their
/// bindings switched over.) Undo actions capture the channel they edited, never "the current channel".
/// </remarks>
public sealed partial class ChannelEditorViewModel : ObservableObject
{
    private static readonly TimeSpan MergeWindow = TimeSpan.FromSeconds(1);

    private readonly UndoHistory _history;
    private readonly Action<Channel> _focusChannel;
    private readonly List<ParamViewModel> _params = [];
    private bool _switching; // controls echo values while switching channels; those aren't edits

    public ChannelEditorViewModel(Channel channel, UndoHistory history, Action<Channel> focusChannel)
    {
        Channel = channel;
        _history = history;
        _focusChannel = focusChannel;
        CreateChoices();

        // ---- Channel strip ----
        Volume = Add("", "Volume", c => c.Volume, (c, v) => c.Volume = v, new ParamScale.Linear(0, 1), Units.Percent, 0.8);
        Pan = Add("", "Pan", c => c.Pan, (c, v) => c.Pan = Math.Round(v, 2), new ParamScale.Linear(-1, 1), Units.Pan, 0);

        // ---- Sound ----
        Level = Add("", "Level", c => c.Instrument.Volume, (c, v) => c.Instrument.Volume = v, new ParamScale.Linear(0, 1), Units.Percent, 0.8);
        UnisonVoices = Add("Unison", "Voices", c => c.Instrument.Unison.Voices, (c, v) => c.Instrument.Unison.Voices = (int)v,
            ParamScale.Stepped.Range(1, UnisonSettings.MaxVoices), Units.Voices, 1);
        UnisonSpread = Add("Unison", "Spread", c => c.Instrument.Unison.Spread, (c, v) => c.Instrument.Unison.Spread = Math.Round(v),
            new ParamScale.Linear(0, 50), Units.Cents, 15);
        FmFeedback = Add("FM", "Feedback", c => c.Instrument.Fm.Feedback, (c, v) => c.Instrument.Fm.Feedback = v,
            new ParamScale.Linear(0, 1), Units.Percent, 0);
        for (int i = 0; i < FmSettings.OperatorCount; i++)
        {
            int op = i;
            string group = $"Operator {op + 1}";
            Operators.Add(new FmOperatorViewModel(op,
                Add(group, "Ratio", c => c.Instrument.Fm.Operators[op].Ratio, (c, v) => c.Instrument.Fm.Operators[op].Ratio = v,
                    new ParamScale.Stepped(FmSettings.Ratios), Units.Ratio, 1),
                Add(group, "Level", c => c.Instrument.Fm.Operators[op].Level, (c, v) => c.Instrument.Fm.Operators[op].Level = v,
                    new ParamScale.Linear(0, 1), Units.Percent, 0),
                Add(group, "Decay", c => c.Instrument.Fm.Operators[op].Decay, (c, v) => c.Instrument.Fm.Operators[op].Decay = v,
                    new ParamScale.Curved(0, 4), Units.SecondsOrOff, 0),
                () => Channel));
        }

        // ---- Pitch ----
        Detune = Add("", "Detune", c => c.Instrument.Detune, (c, v) => c.Instrument.Detune = Math.Round(v),
            new ParamScale.Linear(-100, 100), Units.Cents, 0);
        VibratoDepth = Add("Vibrato", "Depth", c => c.Instrument.Vibrato.Depth, (c, v) => c.Instrument.Vibrato.Depth = Math.Round(v),
            new ParamScale.Linear(0, 100), Units.CentsOrOff, 0);
        VibratoRate = Add("Vibrato", "Rate", c => c.Instrument.Vibrato.Rate, (c, v) => c.Instrument.Vibrato.Rate = v,
            new ParamScale.Exponential(0.5, 12), Units.Hz, 5.5);
        VibratoDelay = Add("Vibrato", "Delay", c => c.Instrument.Vibrato.Delay, (c, v) => c.Instrument.Vibrato.Delay = v,
            new ParamScale.Curved(0, 1.5), Units.Seconds, 0.2);
        Glide = Add("", "Glide", c => c.Instrument.Glide, (c, v) => c.Instrument.Glide = v,
            new ParamScale.Curved(0, 1), Units.SecondsOrOff, 0);
        PitchSweep = Add("Pitch envelope", "Amount", c => c.Instrument.PitchEnvelope.Amount, (c, v) => c.Instrument.PitchEnvelope.Amount = v,
            ParamScale.Stepped.Range(-48, 48), Units.Semitones, 0);
        PitchSweepTime = Add("Pitch envelope", "Time", c => c.Instrument.PitchEnvelope.Decay, (c, v) => c.Instrument.PitchEnvelope.Decay = v,
            new ParamScale.Curved(0.005, 2), Units.Seconds, 0.1);

        // ---- Amp envelope ----
        (Attack, Decay, Sustain, Release) = EnvelopeParams("Amp", c => c.Instrument.Envelope, new Envelope());

        // ---- Filter ----
        Cutoff = Add("Filter", "Cutoff", c => c.Instrument.Filter.Cutoff, (c, v) => c.Instrument.Filter.Cutoff = Math.Round(v),
            new ParamScale.Exponential(FilterSettings.MinCutoff, FilterSettings.MaxCutoff), Units.Hz, 2000);
        Resonance = Add("Filter", "Resonance", c => c.Instrument.Filter.Resonance, (c, v) => c.Instrument.Filter.Resonance = v,
            new ParamScale.Linear(0, 1), Units.Percent, 0.2);
        FilterEnvelopeAmount = Add("Filter", "Env amount", c => c.Instrument.Filter.EnvelopeAmount, (c, v) => c.Instrument.Filter.EnvelopeAmount = Math.Round(v, 1),
            new ParamScale.Linear(-6, 6), Units.Octaves, 0);
        (FilterAttack, FilterDecay, FilterSustain, FilterRelease) =
            EnvelopeParams("Filter", c => c.Instrument.Filter.Envelope, new FilterSettings().Envelope);

        // ---- Effects ----
        DistortionDrive = Add("Distortion", "Drive", c => c.Instrument.Effects.Distortion.Drive, (c, v) => c.Instrument.Effects.Distortion.Drive = v,
            new ParamScale.Linear(0, 1), Units.Percent, 0.4);
        DistortionMix = Add("Distortion", "Mix", c => c.Instrument.Effects.Distortion.Mix, (c, v) => c.Instrument.Effects.Distortion.Mix = v,
            new ParamScale.Linear(0, 1), Units.Percent, 1);
        CrushBits = Add("Bitcrush", "Bits", c => c.Instrument.Effects.Bitcrush.Bits, (c, v) => c.Instrument.Effects.Bitcrush.Bits = (int)v,
            ParamScale.Stepped.Range(1, 16), Units.Bits, 6);
        CrushDownsample = Add("Bitcrush", "Rate", c => c.Instrument.Effects.Bitcrush.Downsample, (c, v) => c.Instrument.Effects.Bitcrush.Downsample = (int)v,
            ParamScale.Stepped.Range(1, 32), Units.Downsample, 4);
        ChorusRate = Add("Chorus", "Rate", c => c.Instrument.Effects.Chorus.Rate, (c, v) => c.Instrument.Effects.Chorus.Rate = v,
            new ParamScale.Exponential(0.1, 5), Units.Hz, 0.8);
        ChorusDepth = Add("Chorus", "Depth", c => c.Instrument.Effects.Chorus.Depth, (c, v) => c.Instrument.Effects.Chorus.Depth = v,
            new ParamScale.Linear(0, 1), Units.Percent, 0.5);
        ChorusMix = Add("Chorus", "Mix", c => c.Instrument.Effects.Chorus.Mix, (c, v) => c.Instrument.Effects.Chorus.Mix = v,
            new ParamScale.Linear(0, 1), Units.Percent, 0.5);
        DelayTime = Add("Delay", "Time", c => c.Instrument.Effects.Delay.Beats, (c, v) => c.Instrument.Effects.Delay.Beats = v,
            new ParamScale.Stepped(DelaySettings.BeatChoices), Units.Beats, 0.75);
        DelayFeedback = Add("Delay", "Feedback", c => c.Instrument.Effects.Delay.Feedback, (c, v) => c.Instrument.Effects.Delay.Feedback = v,
            new ParamScale.Linear(0, 0.95), Units.Percent, 0.35);
        DelayMix = Add("Delay", "Mix", c => c.Instrument.Effects.Delay.Mix, (c, v) => c.Instrument.Effects.Delay.Mix = v,
            new ParamScale.Linear(0, 1), Units.Percent, 0.3);
        ReverbSize = Add("Reverb", "Size", c => c.Instrument.Effects.Reverb.Size, (c, v) => c.Instrument.Effects.Reverb.Size = v,
            new ParamScale.Linear(0, 1), Units.Percent, 0.6);
        ReverbDamping = Add("Reverb", "Damping", c => c.Instrument.Effects.Reverb.Damping, (c, v) => c.Instrument.Effects.Reverb.Damping = v,
            new ParamScale.Linear(0, 1), Units.Percent, 0.4);
        ReverbMix = Add("Reverb", "Mix", c => c.Instrument.Effects.Reverb.Mix, (c, v) => c.Instrument.Effects.Reverb.Mix = v,
            new ParamScale.Linear(0, 1), Units.Percent, 0.25);
    }

    public Channel Channel { get; private set; }

    // ---- Sliders ----

    public ParamViewModel Volume { get; }
    public ParamViewModel Pan { get; }
    public ParamViewModel Level { get; }
    public ParamViewModel UnisonVoices { get; }
    public ParamViewModel UnisonSpread { get; }
    public ParamViewModel FmFeedback { get; }
    public ObservableCollection<FmOperatorViewModel> Operators { get; } = [];
    public ParamViewModel Detune { get; }
    public ParamViewModel VibratoDepth { get; }
    public ParamViewModel VibratoRate { get; }
    public ParamViewModel VibratoDelay { get; }
    public ParamViewModel Glide { get; }
    public ParamViewModel PitchSweep { get; }
    public ParamViewModel PitchSweepTime { get; }
    public ParamViewModel Attack { get; }
    public ParamViewModel Decay { get; }
    public ParamViewModel Sustain { get; }
    public ParamViewModel Release { get; }
    public ParamViewModel Cutoff { get; }
    public ParamViewModel Resonance { get; }
    public ParamViewModel FilterEnvelopeAmount { get; }
    public ParamViewModel FilterAttack { get; }
    public ParamViewModel FilterDecay { get; }
    public ParamViewModel FilterSustain { get; }
    public ParamViewModel FilterRelease { get; }
    public ParamViewModel DistortionDrive { get; }
    public ParamViewModel DistortionMix { get; }
    public ParamViewModel CrushBits { get; }
    public ParamViewModel CrushDownsample { get; }
    public ParamViewModel ChorusRate { get; }
    public ParamViewModel ChorusDepth { get; }
    public ParamViewModel ChorusMix { get; }
    public ParamViewModel DelayTime { get; }
    public ParamViewModel DelayFeedback { get; }
    public ParamViewModel DelayMix { get; }
    public ParamViewModel ReverbSize { get; }
    public ParamViewModel ReverbDamping { get; }
    public ParamViewModel ReverbMix { get; }

    // ---- Choices (combo boxes) ----

    public static IReadOnlyList<Option<InstrumentType>> TypeOptions { get; } =
        [new(InstrumentType.Chip, "Chip"), new(InstrumentType.Fm, "FM")];

    public static IReadOnlyList<Option<Waveform>> WaveOptions { get; } =
    [
        new(Waveform.Square, "Square", "wave-square"), new(Waveform.Pulse25, "Pulse 25%", "wave-pulse25"),
        new(Waveform.Pulse12, "Pulse 12.5%", "wave-pulse12"), new(Waveform.Triangle, "Triangle", "wave-triangle"),
        new(Waveform.Saw, "Saw", "wave-saw"), new(Waveform.Sine, "Sine", "wave-sine"),
        new(Waveform.Noise, "Noise", "wave-noise"), new(Waveform.MetalNoise, "Metal noise", "wave-metal-noise"),
        new(Waveform.Custom, "Drawn", "wave-drawn"),
    ];

    public static IReadOnlyList<Option<FilterMode>> FilterOptions { get; } =
        [new(FilterMode.Off, "Off"), new(FilterMode.LowPass, "Low-pass"), new(FilterMode.HighPass, "High-pass"), new(FilterMode.BandPass, "Band-pass")];

    public static IReadOnlyList<Option<FmAlgorithm>> AlgorithmOptions { get; } =
    [
        new(FmAlgorithm.Serial, "4→3→2→1"), new(FmAlgorithm.Branch, "3→2→1 + 4→1"), new(FmAlgorithm.TwoPairs, "2→1 + 4→3"),
        new(FmAlgorithm.ThreeToOne, "2+3+4 → 1"), new(FmAlgorithm.OneToThree, "4 → 1+2+3"), new(FmAlgorithm.Additive, "1+2+3+4"),
    ];

    /// <summary>The wave picker: one button per waveform.</summary>
    public IReadOnlyList<ChoiceViewModel> WaveChoices { get; private set; } = [];

    /// <summary>The filter type picker.</summary>
    public IReadOnlyList<ChoiceViewModel> FilterChoices { get; private set; } = [];

    private void CreateChoices()
    {
        WaveChoices = [.. WaveOptions.Select(o => new ChoiceViewModel(o, () => Channel.Instrument.Waveform == o.Value, () => Wave = o))];
        FilterChoices = [.. FilterOptions.Select(o => new ChoiceViewModel(o, () => Channel.Instrument.Filter.Mode == o.Value, () => FilterType = o))];
    }

    public Option<InstrumentType> Type
    {
        get => TypeOptions.First(o => o.Value == Channel.Instrument.Type);
        set => ChangeOption(value, c => c.Instrument.Type, (c, v) => c.Instrument.Type = v, "Change instrument type");
    }

    public Option<Waveform> Wave
    {
        get => WaveOptions.First(o => o.Value == Channel.Instrument.Waveform);
        set => ChangeOption(value, c => c.Instrument.Waveform, (c, v) => c.Instrument.Waveform = v, "Change waveform");
    }

    public Option<FilterMode> FilterType
    {
        get => FilterOptions.First(o => o.Value == Channel.Instrument.Filter.Mode);
        set => ChangeOption(value, c => c.Instrument.Filter.Mode, (c, v) => c.Instrument.Filter.Mode = v, "Change filter type");
    }

    public Option<FmAlgorithm> Algorithm
    {
        get => AlgorithmOptions.First(o => o.Value == Channel.Instrument.Fm.Algorithm);
        set => ChangeOption(value, c => c.Instrument.Fm.Algorithm, (c, v) => c.Instrument.Fm.Algorithm = v, "Change FM algorithm");
    }

    /// <summary>The channel's name in capitals, as the panel's heading.</summary>
    public string ChannelTitle => Channel.Name.ToUpperInvariant();

    /// <summary>The CHIP / FM switch: setting one picks that instrument type.</summary>
    public bool IsChipType
    {
        get => IsChip;
        set { if (value) Type = TypeOptions.First(o => o.Value == InstrumentType.Chip); else OnPropertyChanged(); }
    }

    public bool IsFmType
    {
        get => IsFm;
        set { if (value) Type = TypeOptions.First(o => o.Value == InstrumentType.Fm); else OnPropertyChanged(); }
    }

    public Waveform Waveform => Channel.Instrument.Waveform;

    /// <summary>Caption of the little screen at the top of the Sound tab.</summary>
    public string DisplayTitle => IsFm ? "FM / 4 OPERATORS" : $"WAVEFORM / {Wave.Name.ToUpperInvariant()}";

    public string VoiceTypeText => IsFm ? "FM SYNTH" : "CHIP OSCILLATOR";
    public string VoiceTypeDetail => IsFm ? $"Algorithm {Algorithm.Name}" : Wave.Name;

    public bool IsChip => Channel.Instrument.Type == InstrumentType.Chip;
    public bool IsFm => Channel.Instrument.Type == InstrumentType.Fm;
    public bool IsDrawnWave => IsChip && Channel.Instrument.Waveform == Waveform.Custom;
    public bool IsFilterOn => Channel.Instrument.Filter.Mode != FilterMode.Off;

    /// <summary>The drawn waveform (a fresh array each time it changes).</summary>
    public float[] CustomWave => Channel.Instrument.CustomWave;

    // ---- Switches ----

    public bool DistortionOn
    {
        get => Channel.Instrument.Effects.Distortion.Enabled;
        set => ChangeSwitch(value, c => c.Instrument.Effects.Distortion.Enabled, (c, v) => c.Instrument.Effects.Distortion.Enabled = v, "distortion");
    }

    public bool BitcrushOn
    {
        get => Channel.Instrument.Effects.Bitcrush.Enabled;
        set => ChangeSwitch(value, c => c.Instrument.Effects.Bitcrush.Enabled, (c, v) => c.Instrument.Effects.Bitcrush.Enabled = v, "bitcrush");
    }

    public bool ChorusOn
    {
        get => Channel.Instrument.Effects.Chorus.Enabled;
        set => ChangeSwitch(value, c => c.Instrument.Effects.Chorus.Enabled, (c, v) => c.Instrument.Effects.Chorus.Enabled = v, "chorus");
    }

    public bool DelayOn
    {
        get => Channel.Instrument.Effects.Delay.Enabled;
        set => ChangeSwitch(value, c => c.Instrument.Effects.Delay.Enabled, (c, v) => c.Instrument.Effects.Delay.Enabled = v, "delay");
    }

    public bool PingPong
    {
        get => Channel.Instrument.Effects.Delay.PingPong;
        set => ChangeSwitch(value, c => c.Instrument.Effects.Delay.PingPong, (c, v) => c.Instrument.Effects.Delay.PingPong = v, "ping-pong");
    }

    public bool ReverbOn
    {
        get => Channel.Instrument.Effects.Reverb.Enabled;
        set => ChangeSwitch(value, c => c.Instrument.Effects.Reverb.Enabled, (c, v) => c.Instrument.Effects.Reverb.Enabled = v, "reverb");
    }

    // ---- Tabs ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSoundTab), nameof(IsPitchTab), nameof(IsEnvelopeTab), nameof(IsFilterTab), nameof(IsEffectsTab))]
    public partial EditorTab Tab { get; set; } = EditorTab.Sound;

    public bool IsSoundTab { get => Tab == EditorTab.Sound; set { if (value) Tab = EditorTab.Sound; else OnPropertyChanged(); } }
    public bool IsPitchTab { get => Tab == EditorTab.Pitch; set { if (value) Tab = EditorTab.Pitch; else OnPropertyChanged(); } }
    public bool IsEnvelopeTab { get => Tab == EditorTab.Envelope; set { if (value) Tab = EditorTab.Envelope; else OnPropertyChanged(); } }
    public bool IsFilterTab { get => Tab == EditorTab.Filter; set { if (value) Tab = EditorTab.Filter; else OnPropertyChanged(); } }
    public bool IsEffectsTab { get => Tab == EditorTab.Effects; set { if (value) Tab = EditorTab.Effects; else OnPropertyChanged(); } }

    // ---- Whole-instrument edits ----

    /// <summary>Replaces the instrument with a preset (a fresh copy). One undo step.</summary>
    public void ApplyPreset(Instrument preset, string name) =>
        Change(preset, c => c.Instrument, (c, v) => c.Instrument = v, $"Load preset {name}", "preset");

    /// <summary>A stroke on the drawn waveform. Strokes within a second of each other merge into one undo step.</summary>
    public void SetCustomWave(float[] wave) =>
        Change(wave, c => c.Instrument.CustomWave, (c, v) => c.Instrument.CustomWave = v, "Draw waveform", "custom wave");

    [RelayCommand]
    private void DrawnWaveShape(string shape)
    {
        int n = Instrument.CustomWaveLength;
        var random = new Random();
        float[] wave = shape switch
        {
            "saw" => [.. Enumerable.Range(0, n).Select(i => 1f - 2f * i / (n - 1))],
            "square" => [.. Enumerable.Range(0, n).Select(i => i < n / 2 ? 1f : -1f)],
            "random" => [.. Enumerable.Range(0, n).Select(_ => (float)Math.Round(random.NextDouble() * 2 - 1, 2))],
            _ => Instrument.DefaultCustomWave(),
        };
        Change(wave, c => c.Instrument.CustomWave, (c, v) => c.Instrument.CustomWave = v, "Draw waveform", "custom wave shape");
    }

    // ---- Plumbing ----

    public void ShowChannel(Channel channel)
    {
        if (channel == Channel)
            return;
        _switching = true;
        try
        {
            Channel = channel;
            Refresh();
        }
        finally
        {
            _switching = false;
        }
    }

    /// <summary>After the channel was renamed.</summary>
    public void RefreshTitle() => OnPropertyChanged(nameof(ChannelTitle));

    /// <summary>Re-reads everything from the model (after switching channel, undo/redo, or loading a preset).</summary>
    public void Refresh()
    {
        bool wasSwitching = _switching;
        _switching = true; // controls echo values while refreshing; those aren't edits
        try
        {
            foreach (var param in _params)
                param.Refresh();
            foreach (var op in Operators)
                op.Refresh();
            foreach (var choice in WaveChoices.Concat(FilterChoices))
                choice.Refresh();
            OnPropertyChanged(string.Empty);
        }
        finally
        {
            _switching = wasSwitching;
        }
    }

    /// <summary>
    /// Applies and records one change. The getter/setter take the channel as a parameter so undo
    /// changes the channel that was edited, not whichever channel the panel shows by then.
    /// </summary>
    internal void Change<T>(T value, Func<Channel, T> get, Action<Channel, T> set, string undoName, string mergeKey,
        ParamViewModel? param = null)
    {
        var channel = Channel;
        T from = get(channel);
        if (_switching || EqualityComparer<T>.Default.Equals(from, value))
            return;
        set(channel, value);
        AfterChange(param);

        _history.Push(undoName,
            () => { set(channel, from); _focusChannel(channel); },
            () => { set(channel, value); _focusChannel(channel); },
            mergeKey: $"{mergeKey}:{channel.Id}", mergeWindow: MergeWindow);
    }

    /// <summary>A combo box choice. Null happens briefly while a combo box rebinds; ignore it.</summary>
    private void ChangeOption<T>(Option<T>? option, Func<Channel, T> get, Action<Channel, T> set, string undoName)
    {
        if (option is not null)
            Change(option.Value, get, set, undoName, undoName);
    }

    private void ChangeSwitch(bool value, Func<Channel, bool> get, Action<Channel, bool> set, string effect) =>
        Change(value, get, set, $"{(value ? "Turn on" : "Turn off")} {effect}", $"switch {effect}");

    private void AfterChange(ParamViewModel? param)
    {
        if (param is not null)
        {
            param.Refresh();
            if (param == UnisonVoices)
                OnPropertyChanged(string.Empty);
        }
        else
        {
            Refresh(); // choices and switches can change what's shown (e.g. chip vs FM sections)
        }
    }

    private ParamViewModel Add(string group, string label, Func<Channel, double> get, Action<Channel, double> set,
        ParamScale scale, Unit unit, double defaultValue)
    {
        var param = new ParamViewModel(this, group, label, get, set, scale, unit, defaultValue);
        _params.Add(param);
        return param;
    }

    private (ParamViewModel, ParamViewModel, ParamViewModel, ParamViewModel) EnvelopeParams(
        string group, Func<Channel, Envelope> envelope, Envelope defaults) =>
    (
        Add(group, "Attack", c => envelope(c).Attack, (c, v) => envelope(c).Attack = v, new ParamScale.Curved(0.001, 3), Units.Seconds, defaults.Attack),
        Add(group, "Decay", c => envelope(c).Decay, (c, v) => envelope(c).Decay = v, new ParamScale.Curved(0.001, 3), Units.Seconds, defaults.Decay),
        Add(group, "Sustain", c => envelope(c).Sustain, (c, v) => envelope(c).Sustain = v, new ParamScale.Linear(0, 1), Units.Percent, defaults.Sustain),
        Add(group, "Release", c => envelope(c).Release, (c, v) => envelope(c).Release = v, new ParamScale.Curved(0.001, 3), Units.Seconds, defaults.Release)
    );
}
