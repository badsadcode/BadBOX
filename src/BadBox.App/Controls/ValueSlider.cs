using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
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
public sealed class ValueSlider : Control
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<ValueSlider, double>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<int> StepsProperty = AvaloniaProperty.Register<ValueSlider, int>(nameof(Steps));
    public static readonly StyledProperty<bool> IsBipolarProperty = AvaloniaProperty.Register<ValueSlider, bool>(nameof(IsBipolar));
    public static readonly StyledProperty<IBrush?> TrackBrushProperty = AvaloniaProperty.Register<ValueSlider, IBrush?>(nameof(TrackBrush));
    public static readonly StyledProperty<IBrush?> FillBrushProperty = AvaloniaProperty.Register<ValueSlider, IBrush?>(nameof(FillBrush));
    public static readonly StyledProperty<IBrush?> ThumbBrushProperty = AvaloniaProperty.Register<ValueSlider, IBrush?>(nameof(ThumbBrush));
    public static readonly StyledProperty<IBrush?> ThumbBorderBrushProperty = AvaloniaProperty.Register<ValueSlider, IBrush?>(nameof(ThumbBorderBrush));

    private const double ThumbRadius = 6;
    private const double FineFactor = 0.1;

    private bool _dragging;
    private double _lastX;
    private double _dragValue; // unsnapped, so slow drags on stepped sliders still get to the next step

    static ValueSlider()
    {
        AffectsRender<ValueSlider>(ValueProperty, StepsProperty, IsBipolarProperty, TrackBrushProperty, FillBrushProperty,
            ThumbBrushProperty, ThumbBorderBrushProperty, IsPointerOverProperty);
        FocusableProperty.OverrideDefaultValue<ValueSlider>(true);
    }

    public ValueSlider()
    {
        Height = 22;
        MinWidth = 40;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public int Steps { get => GetValue(StepsProperty); set => SetValue(StepsProperty, value); }
    public bool IsBipolar { get => GetValue(IsBipolarProperty); set => SetValue(IsBipolarProperty, value); }
    public IBrush? TrackBrush { get => GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }
    public IBrush? FillBrush { get => GetValue(FillBrushProperty); set => SetValue(FillBrushProperty, value); }
    public IBrush? ThumbBrush { get => GetValue(ThumbBrushProperty); set => SetValue(ThumbBrushProperty, value); }
    public IBrush? ThumbBorderBrush { get => GetValue(ThumbBorderBrushProperty); set => SetValue(ThumbBorderBrushProperty, value); }

    private double TrackLeft => ThumbRadius;
    private double TrackWidth => Math.Max(1, Bounds.Width - 2 * ThumbRadius);
    private double StepSize => Steps > 1 ? 1.0 / (Steps - 1) : 0;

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

        double radius = IsPointerOver || _dragging ? ThumbRadius + 1 : ThumbRadius;
        context.DrawEllipse(ThumbBrush ?? Brushes.White, new Pen(ThumbBorderBrush, 2), new Point(x, middle), radius, radius);
    }

    private void SetFromUser(double value)
    {
        value = Math.Clamp(value, 0, 1);
        if (StepSize > 0)
            value = Math.Round(value / StepSize) * StepSize;
        if (Math.Abs(value - Value) > 1e-9)
            Value = value;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || e.ClickCount > 1)
            return; // a double-click is for resetting; don't move the value first
        Focus();
        var x = e.GetPosition(this).X;
        bool fine = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        // Plain click jumps to the pointer; Shift+click keeps the value and only adjusts finely from there.
        _dragValue = fine ? Value : Math.Clamp((x - TrackLeft) / TrackWidth, 0, 1);
        if (!fine)
            SetFromUser(_dragValue);
        _lastX = x;
        _dragging = true;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging)
            return;
        double x = e.GetPosition(this).X;
        double factor = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? FineFactor : 1;
        _dragValue = Math.Clamp(_dragValue + (x - _lastX) / TrackWidth * factor, 0, 1);
        _lastX = x;
        SetFromUser(_dragValue);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        // Some systems turn Shift+wheel into a sideways scroll, so accept either direction.
        double notches = e.Delta.Y != 0 ? e.Delta.Y : e.Delta.X;
        if (notches == 0)
            return;
        Nudge(Math.Sign(notches), e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int direction = e.Key switch { Key.Right or Key.Up => 1, Key.Left or Key.Down => -1, _ => 0 };
        if (direction == 0)
            return;
        Nudge(direction, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        e.Handled = true;
    }

    /// <summary>One small step: a whole step for stepped settings, else 1% (0.1% with Shift).</summary>
    private void Nudge(int direction, bool fine)
    {
        double step = StepSize > 0 ? StepSize : fine ? 0.001 : 0.01;
        SetFromUser(Value + direction * step);
    }
}
