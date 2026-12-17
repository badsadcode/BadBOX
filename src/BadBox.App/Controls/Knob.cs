using Avalonia;
using Avalonia.Media;

namespace BadBox.App.Controls;

/// <summary>
/// A rotary knob for a 0..1 value, drawn like a hardware pot: tick marks around a 270° sweep, a value arc,
/// and a pointer line on the cap. Drag up or right to turn it up (Shift = 10× finer), mouse wheel,
/// arrow keys. A click never jumps the value: knobs only move by dragging.
/// </summary>
public sealed class Knob : ValueControl
{
    public static readonly StyledProperty<IBrush?> PointerBrushProperty = AvaloniaProperty.Register<Knob, IBrush?>(nameof(PointerBrush));

    /// <summary>Pixels of mouse travel for the whole range.</summary>
    public const double DragRange = 200;

    private const double StartAngle = 135, Sweep = 270;

    static Knob()
    {
        AffectsRender<Knob>(PointerBrushProperty);
        // Size comes from styles (Global.axaml): 56 px, 42 px for small knobs.
        WidthProperty.OverrideDefaultValue<Knob>(56);
        HeightProperty.OverrideDefaultValue<Knob>(56);
    }

    /// <summary>The pointer line on the cap.</summary>
    public IBrush? PointerBrush { get => GetValue(PointerBrushProperty); set => SetValue(PointerBrushProperty, value); }

    protected override double DragDelta(Point from, Point to) => ((to.X - from.X) - (to.Y - from.Y)) / DragRange;

    private static Point OnCircle(Point centre, double radius, double degrees)
    {
        double radians = degrees * Math.PI / 180;
        return new Point(centre.X + radius * Math.Cos(radians), centre.Y + radius * Math.Sin(radians));
    }

    private static StreamGeometry Arc(Point centre, double radius, double fromDegrees, double toDegrees)
    {
        var geometry = new StreamGeometry();
        using var context = geometry.Open();
        context.BeginFigure(OnCircle(centre, radius, fromDegrees), false);
        context.ArcTo(OnCircle(centre, radius, toDegrees), new Size(radius, radius), 0,
            Math.Abs(toDegrees - fromDegrees) > 180, toDegrees >= fromDegrees ? SweepDirection.Clockwise : SweepDirection.CounterClockwise);
        context.EndFigure(false);
        return geometry;
    }

    public override void Render(DrawingContext context)
    {
        double size = Math.Min(Bounds.Width, Bounds.Height);
        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        double outer = size / 2 - 1;
        double arcRadius = outer - 5;
        double capRadius = outer - 10;
        double value = Math.Clamp(Value, 0, 1);
        double angle = StartAngle + Sweep * value;

        context.DrawEllipse(Brushes.Transparent, null, centre, outer, outer); // whole area grabbable

        // Tick marks: one per step for stepped settings (when few enough), else eleven.
        var tickPen = new Pen(TrackBrush ?? Brushes.Gray, 1.2, lineCap: PenLineCap.Round);
        int ticks = Steps is > 1 and <= 13 ? Steps : 11;
        for (int i = 0; i < ticks; i++)
        {
            double a = StartAngle + Sweep * i / (ticks - 1);
            context.DrawLine(tickPen, OnCircle(centre, outer - 1.5, a), OnCircle(centre, outer + 0.5, a));
        }

        // Value arc on a faint track; bipolar settings grow from the top.
        using (context.PushOpacity(0.35))
            context.DrawGeometry(null, new Pen(TrackBrush ?? Brushes.Gray, 2), Arc(centre, arcRadius, StartAngle, StartAngle + Sweep));
        double from = IsBipolar ? StartAngle + Sweep / 2 : StartAngle;
        if (Math.Abs(angle - from) > 0.5)
            context.DrawGeometry(null, new Pen(FillBrush ?? Brushes.HotPink, 2.5, lineCap: PenLineCap.Round), Arc(centre, arcRadius, from, angle));

        // The cap: shadow, body, rim.
        context.DrawEllipse(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), null, centre + new Point(0, 2), capRadius, capRadius);
        var rim = new Pen(IsPointerOver || IsDragging ? FillBrush ?? Brushes.HotPink : ThumbBorderBrush ?? Brushes.Gray, 1);
        context.DrawEllipse(ThumbBrush ?? Brushes.DimGray, rim, centre, capRadius, capRadius);

        // Pointer line.
        var pointerPen = new Pen(PointerBrush ?? Brushes.Orange, 2.5, lineCap: PenLineCap.Round);
        context.DrawLine(pointerPen, OnCircle(centre, capRadius * 0.35, angle), OnCircle(centre, capRadius * 0.85, angle));
    }
}
