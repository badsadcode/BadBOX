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
    private readonly Unit _unit;
    private readonly double _default;
    private readonly string _undoName;

    public ParamViewModel(ChannelEditorViewModel owner, string group, string label,
        Func<Channel, double> get, Action<Channel, double> set, ParamScale scale, Unit unit, double defaultValue)
    {
        _owner = owner;
        _get = get;
        _set = set;
        _scale = scale;
        _unit = unit;
        _default = defaultValue;
        Label = label;
        Key = $"{group}.{label}";
        _undoName = $"Change {(group.Length > 0 ? group + " " : "")}{label}".ToLowerInvariant();
    }

    public string Label { get; }

    /// <summary>Unique name, also the undo merge key: dragging one slider for a moment is one undo step.</summary>
    public string Key { get; }

    public double Value => _get(_owner.Channel);
    public string Text => _unit.Format(Value);

    /// <summary>Zero sits in the middle (pan, detune…): the slider fills from the centre.</summary>
    public bool IsBipolar => Math.Abs(_scale.ToPosition(0) - 0.5) < 1e-6;

    /// <summary>Number of slider positions (stepped parameters), or 0 for continuous.</summary>
    public int Steps => _scale.Steps;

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

    /// <summary>
    /// A value typed by the user. Returns false (and changes nothing) if it can't be read. Out-of-range values
    /// are clamped, and stepped parameters snap to the nearest allowed value.
    /// </summary>
    public bool TrySetText(string text)
    {
        if (_unit.Parse(text) is not { } value || !double.IsFinite(value))
            return false;
        SetValue(_scale.ToValue(Math.Clamp(_scale.ToPosition(value), 0, 1)));
        Refresh(); // show the clamped/snapped result even if nothing changed
        return true;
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

/// <summary>What a combo box shows for a choice: its name, and optionally an icon (file name in Assets/Icons).</summary>
public interface IOption
{
    string Name { get; }
    string? Icon { get; }
}

/// <summary>A choice in a combo box, with a friendly name and an optional icon.</summary>
public sealed record Option<T>(T Value, string Name, string? Icon = null) : IOption
{
    public override string ToString() => Name;
}

/// <summary>
/// How a parameter's value is shown, and how a typed value is read back. Typing accepts what's shown
/// ("250 ms", "2.4 kHz", "L 30", "1/8 dotted") and shorthands: a bare number means the shown unit.
/// </summary>
public sealed record Unit(Func<double, string> Format, Func<string, double?> Parse);

/// <summary>The units used in the instrument panel.</summary>
public static class Units
{
    private static readonly System.Text.RegularExpressions.Regex NumberAndSuffix =
        new(@"^\s*([+-]?(?:\d+(?:[.,]\d*)?|[.,]\d+))\s*(.*?)\s*$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Splits "250 ms" into (250, "ms"). Accepts a comma as decimal point.</summary>
    public static (double Number, string Suffix)? Split(string text)
    {
        var match = NumberAndSuffix.Match(text ?? "");
        if (!match.Success || !double.TryParse(match.Groups[1].Value.Replace(',', '.'),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double number))
            return null;
        return (number, match.Groups[2].Value.Trim().ToLowerInvariant());
    }

    private static bool IsOff(string text) => text.Trim().Equals("off", StringComparison.OrdinalIgnoreCase);

    private static double? Plain(string text) => Split(text)?.Number;

    public static Unit Percent { get; } = new(v => $"{v * 100:0}%", t => Plain(t) / 100);

    public static Unit Hz { get; } = new(
        v => v >= 1000 ? $"{v / 1000:0.0} kHz" : v >= 10 ? $"{v:0} Hz" : $"{v:0.0} Hz",
        t => Split(t) is var (n, suffix) ? suffix.StartsWith('k') ? n * 1000 : n : null);

    /// <summary>Times: a bare number is milliseconds ("250"); add "s" for seconds ("1.5s").</summary>
    public static Unit Seconds { get; } = new(
        v => v < 1 ? $"{v * 1000:0} ms" : $"{v:0.00} s",
        t => Split(t) is var (n, suffix) ? suffix == "s" || suffix.StartsWith("sec") ? n : n / 1000 : null);

    public static Unit SecondsOrOff { get; } = new(
        v => v <= 0.0005 ? "off" : Seconds.Format(v),
        t => IsOff(t) ? 0 : Seconds.Parse(t));

    public static Unit Cents { get; } = new(v => $"{v:+0;-0;0} ct", Plain);
    public static Unit CentsOrOff { get; } = new(v => v == 0 ? "off" : Cents.Format(v), t => IsOff(t) ? 0 : Plain(t));
    public static Unit Semitones { get; } = new(v => v == 0 ? "off" : $"{v:+0;-0} st", t => IsOff(t) ? 0 : Plain(t));
    public static Unit Octaves { get; } = new(v => Math.Abs(v) < 0.005 ? "0" : $"{v:+0.0;-0.0} oct", Plain);
    public static Unit Ratio { get; } = new(v => $"×{v:0.##}", t => Plain(t.TrimStart('×', 'x', 'X')));
    public static Unit Bits { get; } = new(v => $"{v:0} bit", Plain);
    public static Unit Voices { get; } = new(v => v <= 1 ? "off" : $"{v:0} voices", t => IsOff(t) ? 1 : Plain(t));

    /// <summary>Pan: "L 30", "R 100", "C", or a signed number in percent ("-30").</summary>
    public static Unit Pan { get; } = new(
        v => Math.Abs(v) < 0.005 ? "C" : $"{(v < 0 ? "L" : "R")} {Math.Abs(v) * 100:0}",
        t =>
        {
            string text = t.Trim().ToUpperInvariant();
            if (text is "C" or "CENTER" or "CENTRE")
                return 0;
            if (text.StartsWith('L') || text.StartsWith('R'))
                return Plain(text[1..]) is { } n ? (text[0] == 'L' ? -n : n) / 100 : null;
            return Plain(text) / 100;
        });

    /// <summary>Sample-rate reduction: "full" or "1/4 rate" (typing "4" or "1/4" both mean every 4th sample).</summary>
    public static Unit Downsample { get; } = new(
        v => v <= 1 ? "full" : $"1/{v:0} rate",
        t => t.Trim().StartsWith("full", StringComparison.OrdinalIgnoreCase) || IsOff(t) ? 1
           : t.Contains('/') ? Plain(t[(t.IndexOf('/') + 1)..]) : Plain(t));

    /// <summary>Note lengths for the delay: "1/8", "1/8 dotted", "1/8 triplet", or a number of beats.</summary>
    public static Unit Beats { get; } = new(
        beats => beats switch
        {
            0.25 => "1/16",
            0.5 => "1/8",
            0.75 => "1/8 dotted",
            1 => "1/4",
            1.5 => "1/4 dotted",
            2 => "1/2",
            _ when Math.Abs(beats - 1 / 3.0) < 1e-6 => "1/8 triplet",
            _ => $"{beats:0.##} beats",
        },
        t =>
        {
            string text = t.Trim().ToLowerInvariant();
            int slash = text.IndexOf('/');
            if (slash < 0)
                return Plain(text);
            if (Plain(text[..slash]) is not { } top || Split(text[(slash + 1)..]) is not var (bottom, rest) || bottom == 0)
                return null;
            double beats = 4 * top / bottom; // in quarter notes
            // "1/8 dotted", "1/8d" or musicians' shorthand "1/8." (that dot would otherwise read as a decimal point)
            if (rest.StartsWith('d') || rest.StartsWith('.') || text.EndsWith('.')) beats *= 1.5;
            else if (rest.StartsWith('t')) beats *= 2 / 3.0;
            return beats;
        });
}
