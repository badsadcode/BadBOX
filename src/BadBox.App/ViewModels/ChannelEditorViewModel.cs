using System.Runtime.CompilerServices;
using BadBox.Core;

namespace BadBox.App.ViewModels;

/// <summary>
/// The side panel for the selected channel: its mixer settings (volume, pan) and its instrument.
/// Every change is undoable; dragging a slider for a moment counts as one undo step.
/// </summary>
/// <remarks>
/// There is one instance for the whole window; <see cref="ShowChannel"/> points it at another channel.
/// Replacing the instance instead made the panel's controls write the old channel's values into the new
/// one while their bindings switched over (a combo box resetting its selection, for example).
/// </remarks>
public sealed class ChannelEditorViewModel(Channel channel, UndoHistory history, Action<Channel> focusChannel) : ViewModelBase
{
    private static readonly TimeSpan MergeWindow = TimeSpan.FromSeconds(1);
    private static readonly IReadOnlyList<Waveform> AllWaveforms = Enum.GetValues<Waveform>();

    // True while the panel switches channels: controls echo values back then, and those echoes aren't edits.
    private bool _switching;

    public Channel Channel { get; private set; } = channel;

    /// <summary>Shared list: a new list per channel would make the combo box reset its selection.</summary>
    public IReadOnlyList<Waveform> Waveforms => AllWaveforms;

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

    // ---- Channel strip ----

    public double Volume
    {
        get => Channel.Volume;
        set => Change(value, c => c.Volume, (c, v) => c.Volume = v, "Change channel volume");
    }
    public string VolumeText => Percent(Volume);

    public double Pan
    {
        get => Channel.Pan;
        set => Change(Math.Round(value, 2), c => c.Pan, (c, v) => c.Pan = v, "Change pan");
    }
    public string PanText => Math.Abs(Pan) < 0.005 ? "C" : $"{(Pan < 0 ? "L" : "R")} {Math.Abs(Pan) * 100:0}";

    // ---- Instrument ----

    public Waveform Waveform
    {
        get => Channel.Instrument.Waveform;
        set => Change(value, c => c.Instrument.Waveform, (c, v) => c.Instrument.Waveform = v, "Change waveform");
    }

    public double Level
    {
        get => Channel.Instrument.Volume;
        set => Change(value, c => c.Instrument.Volume, (c, v) => c.Instrument.Volume = v, "Change instrument level");
    }
    public string LevelText => Percent(Level);

    public double Detune
    {
        get => Channel.Instrument.Detune;
        set => Change(Math.Round(value), c => c.Instrument.Detune, (c, v) => c.Instrument.Detune = v, "Change detune");
    }
    public string DetuneText => $"{Detune:+0;-0;0} ct";

    // ---- Envelope (times use a curved scale: fine control for short times, still reaching 3 s) ----

    public double Attack
    {
        get => EnvelopeScale.ToSlider(Channel.Instrument.Envelope.Attack);
        set
        {
            if (!SliderMoved(value, Attack))
                return;
            Change(EnvelopeScale.ToSeconds(value), c => c.Instrument.Envelope.Attack, (c, v) => c.Instrument.Envelope.Attack = v, "Change attack");
        }
    }
    public string AttackText => EnvelopeScale.Format(Channel.Instrument.Envelope.Attack);

    public double Decay
    {
        get => EnvelopeScale.ToSlider(Channel.Instrument.Envelope.Decay);
        set
        {
            if (!SliderMoved(value, Decay))
                return;
            Change(EnvelopeScale.ToSeconds(value), c => c.Instrument.Envelope.Decay, (c, v) => c.Instrument.Envelope.Decay = v, "Change decay");
        }
    }
    public string DecayText => EnvelopeScale.Format(Channel.Instrument.Envelope.Decay);

    public double Sustain
    {
        get => Channel.Instrument.Envelope.Sustain;
        set => Change(value, c => c.Instrument.Envelope.Sustain, (c, v) => c.Instrument.Envelope.Sustain = v, "Change sustain");
    }
    public string SustainText => Percent(Sustain);

    public double Release
    {
        get => EnvelopeScale.ToSlider(Channel.Instrument.Envelope.Release);
        set
        {
            if (!SliderMoved(value, Release))
                return;
            Change(EnvelopeScale.ToSeconds(value), c => c.Instrument.Envelope.Release, (c, v) => c.Instrument.Envelope.Release = v, "Change release");
        }
    }
    public string ReleaseText => EnvelopeScale.Format(Channel.Instrument.Envelope.Release);

    /// <summary>Re-reads everything from the model (after undo/redo).</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);

    /// <summary>
    /// Applies and records one setting change. The getter/setter take the channel as a parameter so undo
    /// changes the channel that was edited, not whichever channel the panel shows by then.
    /// </summary>
    private void Change<T>(T value, Func<Channel, T> get, Action<Channel, T> set, string undoName, [CallerMemberName] string property = "")
    {
        var channel = Channel;
        T from = get(channel);
        if (_switching || EqualityComparer<T>.Default.Equals(from, value))
            return;
        set(channel, value);
        OnPropertyChanged(property);
        OnPropertyChanged(property + "Text");

        history.Push(undoName,
            () => { set(channel, from); focusChannel(channel); },
            () => { set(channel, value); focusChannel(channel); },
            mergeKey: $"{property}:{channel.Id}", mergeWindow: MergeWindow);
    }

    /// <summary>
    /// Sliders write their value back when they appear. For curved scales that value, converted back to seconds,
    /// can differ in the last digits from what's stored, which would record a fake edit. Compare positions instead.
    /// </summary>
    private static bool SliderMoved(double newPosition, double currentPosition) => Math.Abs(newPosition - currentPosition) > 1e-6;

    private static string Percent(double value) => $"{value * 100:0}%";
}

/// <summary>Maps envelope times (seconds) to slider positions (0..1) on a cubic curve, and back.</summary>
public static class EnvelopeScale
{
    private const double Min = 0.001, Range = 2.999;

    public static double ToSeconds(double slider) => Math.Round(Min + Range * Math.Pow(Math.Clamp(slider, 0, 1), 3), 4);

    public static double ToSlider(double seconds) => Math.Cbrt(Math.Clamp((seconds - Min) / Range, 0, 1));

    public static string Format(double seconds) => seconds < 1 ? $"{seconds * 1000:0} ms" : $"{seconds:0.00} s";
}
