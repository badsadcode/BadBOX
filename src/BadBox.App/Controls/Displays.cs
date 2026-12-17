using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BadBox.Audio;
using BadBox.Core;

namespace BadBox.App.Controls;

/// <summary>Shared look of the little screens in the synth panel: a faint grid and a glowing line.</summary>
public abstract class ScopeBase : Control
{
    public static readonly StyledProperty<IBrush?> LineBrushProperty = AvaloniaProperty.Register<ScopeBase, IBrush?>(nameof(LineBrush));
    public static readonly StyledProperty<IBrush?> GridBrushProperty = AvaloniaProperty.Register<ScopeBase, IBrush?>(nameof(GridBrush));

    static ScopeBase() => AffectsRender<ScopeBase>(LineBrushProperty, GridBrushProperty);

    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public IBrush? GridBrush { get => GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }

    protected void DrawGrid(DrawingContext context, int columns, int rows)
    {
        var pen = new Pen(GridBrush ?? Brushes.DimGray, 1);
        for (int i = 1; i < columns; i++)
        {
            double x = Math.Round(Bounds.Width * i / columns) + 0.5;
            context.DrawLine(pen, new Point(x, 0), new Point(x, Bounds.Height));
        }
        for (int i = 1; i < rows; i++)
        {
            double y = Math.Round(Bounds.Height * i / rows) + 0.5;
            context.DrawLine(pen, new Point(0, y), new Point(Bounds.Width, y));
        }
    }

    /// <summary>The trace: a soft wide glow under a crisp line.</summary>
    protected void DrawTrace(DrawingContext context, IReadOnlyList<Point> points)
    {
        if (points.Count < 2)
            return;
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(points[0], false);
            for (int i = 1; i < points.Count; i++)
                g.LineTo(points[i]);
            g.EndFigure(false);
        }
        var brush = LineBrush ?? Brushes.HotPink;
        using (context.PushOpacity(0.25))
            context.DrawGeometry(null, new Pen(brush, 5, lineJoin: PenLineJoin.Round), geometry);
        context.DrawGeometry(null, new Pen(brush, 1.6, lineJoin: PenLineJoin.Round), geometry);
    }
}

/// <summary>Two and a half cycles of a chip waveform, like an oscilloscope.</summary>
public sealed class WaveScope : ScopeBase
{
    public static readonly StyledProperty<Waveform> WaveformProperty = AvaloniaProperty.Register<WaveScope, Waveform>(nameof(Waveform));

    private const double Cycles = 2.5;

    static WaveScope() => AffectsRender<WaveScope>(WaveformProperty);

    public Waveform Waveform { get => GetValue(WaveformProperty); set => SetValue(WaveformProperty, value); }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        DrawGrid(context, 10, 4);
        double top = 10, height = Math.Max(1, Bounds.Height - 20);
        int samples = (int)Math.Max(60, Bounds.Width);
        var points = new List<Point>(samples * 2);
        for (int i = 0; i <= samples; i++)
        {
            double position = (double)i / samples;
            double value = Sample(position * Cycles % 1, (int)(position * Cycles * 32));
            var point = new Point(position * Bounds.Width, top + (1 - value) / 2 * height);
            // Hard edges stay vertical: repeat the previous level at the new x before jumping.
            if (points.Count > 0 && Math.Abs(points[^1].Y - point.Y) > height * 0.5)
                points.Add(new Point(point.X, points[^1].Y));
            points.Add(point);
        }
        DrawTrace(context, points);
    }

    private double Sample(double phase, int step) => Waveform switch
    {
        // Noise has no fixed shape: show a steady random-looking staircase (metal noise repeats sooner).
        Waveform.Noise => Hash(step) * 1.8 - 0.9,
        Waveform.MetalNoise => Hash(step % 7) * 1.8 - 0.9,
        _ => Oscillator.Sample(Waveform, phase, 0) * 0.9,
    };

    private static double Hash(int n)
    {
        uint x = (uint)n * 2654435761u;
        x ^= x >> 13;
        x *= 0x5bd1e995;
        return (x & 0xFFFF) / 65535.0;
    }
}

/// <summary>An attack-decay-sustain-release shape, drawn from the envelope's four settings.</summary>
public sealed class EnvelopeScope : ScopeBase
{
    public static readonly StyledProperty<double> AttackProperty = AvaloniaProperty.Register<EnvelopeScope, double>(nameof(Attack));
    public static readonly StyledProperty<double> DecayProperty = AvaloniaProperty.Register<EnvelopeScope, double>(nameof(Decay));
    public static readonly StyledProperty<double> SustainProperty = AvaloniaProperty.Register<EnvelopeScope, double>(nameof(Sustain));
    public static readonly StyledProperty<double> ReleaseProperty = AvaloniaProperty.Register<EnvelopeScope, double>(nameof(Release));

    static EnvelopeScope() => AffectsRender<EnvelopeScope>(AttackProperty, DecayProperty, SustainProperty, ReleaseProperty);

    /// <summary>Seconds.</summary>
    public double Attack { get => GetValue(AttackProperty); set => SetValue(AttackProperty, value); }
    /// <summary>Seconds.</summary>
    public double Decay { get => GetValue(DecayProperty); set => SetValue(DecayProperty, value); }
    /// <summary>Level, 0..1.</summary>
    public double Sustain { get => GetValue(SustainProperty); set => SetValue(SustainProperty, value); }
    /// <summary>Seconds.</summary>
    public double Release { get => GetValue(ReleaseProperty); set => SetValue(ReleaseProperty, value); }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        DrawGrid(context, 8, 4);
        // Times on a square-root scale so short and long settings both read well; the held part gets a fixed width.
        static double Span(double seconds) => Math.Sqrt(Math.Max(0, seconds));
        double attack = Span(Attack), decay = Span(Decay), release = Span(Release), hold = 0.6;
        double total = Math.Max(1e-6, attack + decay + hold + release);
        double scale = (Bounds.Width - 12) / total;
        double top = 8, height = Math.Max(1, Bounds.Height - 16);
        double Y(double level) => top + (1 - level) * height;
        double sustain = Math.Clamp(Sustain, 0, 1);

        double x = 6;
        var points = new List<Point> { new(x, Y(0)) };
        x += attack * scale;
        points.Add(new Point(x, Y(1)));
        // Decay curves down (exponential-looking) to the sustain level.
        for (int i = 1; i <= 12; i++)
            points.Add(new Point(x + decay * scale * i / 12, Y(sustain + (1 - sustain) * Math.Pow(1 - i / 12.0, 2))));
        x += decay * scale + hold * scale;
        points.Add(new Point(x, Y(sustain)));
        for (int i = 1; i <= 12; i++)
            points.Add(new Point(x + release * scale * i / 12, Y(sustain * Math.Pow(1 - i / 12.0, 2))));
        DrawTrace(context, points);
    }
}

/// <summary>Decoration: a row of vent slots, like the grille on a hardware synth.</summary>
public sealed class Grille : Control
{
    public static readonly StyledProperty<IBrush?> SlotBrushProperty = AvaloniaProperty.Register<Grille, IBrush?>(nameof(SlotBrush));
    public static readonly StyledProperty<IBrush?> EdgeBrushProperty = AvaloniaProperty.Register<Grille, IBrush?>(nameof(EdgeBrush));

    static Grille() => AffectsRender<Grille>(SlotBrushProperty, EdgeBrushProperty);

    public Grille() => Height = 24;

    public IBrush? SlotBrush { get => GetValue(SlotBrushProperty); set => SetValue(SlotBrushProperty, value); }
    public IBrush? EdgeBrush { get => GetValue(EdgeBrushProperty); set => SetValue(EdgeBrushProperty, value); }

    public override void Render(DrawingContext context)
    {
        const double slot = 7, gap = 6;
        int count = (int)((Bounds.Width + gap) / (slot + gap));
        double start = (Bounds.Width - (count * (slot + gap) - gap)) / 2;
        var pen = new Pen(EdgeBrush, 1);
        for (int i = 0; i < count; i++)
            context.DrawRectangle(SlotBrush, pen, new Rect(start + i * (slot + gap), 0.5, slot, Bounds.Height - 1), 3.5, 3.5);
    }
}
