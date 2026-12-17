using BadBox.Core;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BadBox.App.ViewModels;

/// <summary>
/// How a parameter's real value maps to a slider position (always 0..1). Keeping every slider 0..1 means
/// a slider never clamps a value it was given, which would otherwise sneak a fake edit into the undo history.
/// </summary>
public abstract record ParamScale
{
    public abstract double ToValue(double position);
    public abstract double ToPosition(double value);

    /// <summary>Number of distinct positions, or 0 for continuous.</summary>
    public virtual int Steps => 0;

    /// <summary>Straight line from min to max.</summary>
    public sealed record Linear(double Min, double Max) : ParamScale
    {
        public override double ToValue(double p) => Min + (Max - Min) * p;
        public override double ToPosition(double v) => (v - Min) / (Max - Min);
    }

    /// <summary>Equal slider distance per doubling: right for frequencies and rates.</summary>
    public sealed record Exponential(double Min, double Max) : ParamScale
    {
        public override double ToValue(double p) => Min * Math.Pow(Max / Min, p);
        public override double ToPosition(double v) => Math.Log(Math.Max(v, Min) / Min) / Math.Log(Max / Min);
    }

    /// <summary>Cubic curve: fine control near the minimum (short times), still reaching the maximum.</summary>
    public sealed record Curved(double Min, double Max) : ParamScale
    {
        public override double ToValue(double p) => Min + (Max - Min) * p * p * p;
        public override double ToPosition(double v) => Math.Cbrt(Math.Clamp((v - Min) / (Max - Min), 0, 1));
    }

    /// <summary>A fixed list of values; the slider snaps between them.</summary>
    public sealed record Stepped(IReadOnlyList<double> Values) : ParamScale
    {
        public override int Steps => Values.Count;
        public override double ToValue(double p) => Values[(int)Math.Round(Math.Clamp(p, 0, 1) * (Values.Count - 1))];
        public override double ToPosition(double v)
        {
            int nearest = 0;
            for (int i = 1; i < Values.Count; i++)
                if (Math.Abs(Values[i] - v) < Math.Abs(Values[nearest] - v))
                    nearest = i;
            return Values.Count == 1 ? 0 : (double)nearest / (Values.Count - 1);
        }

        public static Stepped Range(int from, int to) => new([.. Enumerable.Range(from, to - from + 1).Select(i => (double)i)]);
    }
}

/// <summary>One slider in the instrument panel: label, position, value text, undo, double-click to reset.</summary>
public sealed partial class ParamViewModel : ObservableObject
{
    private readonly ChannelEditorViewModel _owner;
    private readonly Func<Channel, double> _get;
    private readonly Action<Channel, double> _set;
    private readonly ParamScale _scale;
    private readonly Func<double, string> _format;
    private readonly double _default;
    private readonly string _undoName;

    public ParamViewModel(ChannelEditorViewModel owner, string group, string label,
        Func<Channel, double> get, Action<Channel, double> set, ParamScale scale, Func<double, string> format, double defaultValue)
    {
        _owner = owner;
        _get = get;
        _set = set;
        _scale = scale;
        _format = format;
        _default = defaultValue;
        Label = label;
        Key = $"{group}.{label}";
        _undoName = $"Change {(group.Length > 0 ? group + " " : "")}{label}".ToLowerInvariant();
    }

    public string Label { get; }

    /// <summary>Unique name, also the undo merge key: dragging one slider for a moment is one undo step.</summary>
    public string Key { get; }

    public double Value => _get(_owner.Channel);
    public string Text => _format(Value);

    public bool Snaps => _scale.Steps > 1;
    public double TickFrequency => Snaps ? 1.0 / (_scale.Steps - 1) : 0.01;

    public double Position
    {
        get => Math.Clamp(_scale.ToPosition(Value), 0, 1);
        set
        {
            // Sliders echo their value back when they appear or rebind; only a real move is an edit.
            if (Math.Abs(value - Position) < 1e-6)
                return;
            SetValue(_scale.ToValue(Math.Clamp(value, 0, 1)));
        }
    }

    /// <summary>Back to the default (double-click on the slider).</summary>
    public void Reset() => SetValue(_default);

    public void SetValue(double value) => _owner.Change(value, _get, _set, _undoName, Key, this);

    public void Refresh()
    {
        OnPropertyChanged(nameof(Position));
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Value));
    }
}

/// <summary>A choice in a combo box, with a friendly name.</summary>
public sealed record Option<T>(T Value, string Name)
{
    public override string ToString() => Name;
}

/// <summary>Value formatting for the instrument panel.</summary>
public static class Format
{
    public static string Percent(double v) => $"{v * 100:0}%";
    public static string Hz(double v) => v >= 1000 ? $"{v / 1000:0.0} kHz" : v >= 10 ? $"{v:0} Hz" : $"{v:0.0} Hz";
    public static string Cents(double v) => $"{v:+0;-0;0} ct";
    public static string Semitones(double v) => v == 0 ? "off" : $"{v:+0;-0} st";
    public static string Octaves(double v) => Math.Abs(v) < 0.005 ? "0" : $"{v:+0.0;-0.0} oct";
    public static string Seconds(double v) => v < 1 ? $"{v * 1000:0} ms" : $"{v:0.00} s";
    public static string SecondsOrOff(double v) => v <= 0.0005 ? "off" : Seconds(v);
    public static string Pan(double v) => Math.Abs(v) < 0.005 ? "C" : $"{(v < 0 ? "L" : "R")} {Math.Abs(v) * 100:0}";
    public static string Ratio(double v) => $"×{v:0.##}";
    public static string Count(double v) => $"{v:0}";
    public static string Bits(double v) => $"{v:0} bit";
    public static string Times(double v) => v <= 1 ? "full" : $"1/{v:0} rate";
    public static string Voices(double v) => v <= 1 ? "off" : $"{v:0} voices";

    public static string Beats(double beats) => beats switch
    {
        0.25 => "1/16",
        0.5 => "1/8",
        0.75 => "1/8 dotted",
        1 => "1/4",
        1.5 => "1/4 dotted",
        2 => "1/2",
        _ when Math.Abs(beats - 1 / 3.0) < 1e-6 => "1/8 triplet",
        _ => $"{beats:0.##} beats",
    };
}
