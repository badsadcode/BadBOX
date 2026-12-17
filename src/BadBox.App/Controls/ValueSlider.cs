using Avalonia;
using Avalonia.Media;

namespace BadBox.App.Controls;

/// <summary>
/// A slider made for sound settings, where precision matters (0..1 value).
/// Drag anywhere (Shift = 10× finer), mouse wheel for small steps (Shift = finer), arrow keys when focused.
/// Stepped settings move one step at a time. Bipolar settings (pan, detune) fill from the centre.
/// </summary>
/// <remarks>
/// Dragging is relative: after the first click puts the value under the pointer, moving changes it by how far
/// the mouse moved, so holding Shift mid-drag slows it down without a jump.
/// </remarks>
public sealed class ValueSlider : ValueControl
{
    private const double ThumbRadius = 6;

    public ValueSlider()
    {
        Height = 22;
        MinWidth = 40;
    }

    private double TrackLeft => ThumbRadius;
    private double TrackWidth => Math.Max(1, Bounds.Width - 2 * ThumbRadius);

    protected override double DragDelta(Point from, Point to) => (to.X - from.X) / TrackWidth;
    protected override double? ValueAt(Point point) => (point.X - TrackLeft) / TrackWidth;

    public override void Render(DrawingContext context)
    {
        double middle = Bounds.Height / 2;
        double value = Math.Clamp(Value, 0, 1);
        double x = TrackLeft + value * TrackWidth;
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size)); // whole area clickable
        context.DrawRectangle(TrackBrush ?? Brushes.Gray, null, new Rect(TrackLeft, middle - 2, TrackWidth, 4), 2, 2);

        double from = IsBipolar ? TrackLeft + TrackWidth / 2 : TrackLeft;
        context.DrawRectangle(FillBrush ?? Brushes.HotPink, null,
            new Rect(Math.Min(from, x), middle - 2, Math.Abs(x - from), 4), 2, 2);
        if (IsBipolar)
            context.FillRectangle(TrackBrush ?? Brushes.Gray, new Rect(from - 0.5, middle - 5, 1, 10)); // centre mark

        double radius = IsPointerOver || IsDragging ? ThumbRadius + 1 : ThumbRadius;
        context.DrawEllipse(ThumbBrush ?? Brushes.White, new Pen(ThumbBorderBrush, 2), new Point(x, middle), radius, radius);
    }
}
