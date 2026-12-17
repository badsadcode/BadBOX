using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace BadBox.App.Controls;

/// <summary>
/// What sliders and knobs share: a 0..1 value, optional steps, a bipolar look (pan, detune),
/// relative dragging with Shift for 10× finer moves, the mouse wheel and arrow keys.
/// Subclasses say how far the pointer must move for the whole range, and draw themselves.
/// </summary>
public abstract class ValueControl : Control
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<ValueControl, double>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<int> StepsProperty = AvaloniaProperty.Register<ValueControl, int>(nameof(Steps));
    public static readonly StyledProperty<bool> IsBipolarProperty = AvaloniaProperty.Register<ValueControl, bool>(nameof(IsBipolar));
    public static readonly StyledProperty<IBrush?> TrackBrushProperty = AvaloniaProperty.Register<ValueControl, IBrush?>(nameof(TrackBrush));
    public static readonly StyledProperty<IBrush?> FillBrushProperty = AvaloniaProperty.Register<ValueControl, IBrush?>(nameof(FillBrush));
    public static readonly StyledProperty<IBrush?> ThumbBrushProperty = AvaloniaProperty.Register<ValueControl, IBrush?>(nameof(ThumbBrush));
    public static readonly StyledProperty<IBrush?> ThumbBorderBrushProperty = AvaloniaProperty.Register<ValueControl, IBrush?>(nameof(ThumbBorderBrush));

    protected const double FineFactor = 0.1;

    private bool _dragging;
    private Point _last;
    private double _dragValue; // unsnapped, so slow drags on stepped controls still get to the next step

    static ValueControl()
    {
        AffectsRender<ValueControl>(ValueProperty, StepsProperty, IsBipolarProperty, TrackBrushProperty, FillBrushProperty,
            ThumbBrushProperty, ThumbBorderBrushProperty, IsPointerOverProperty);
        FocusableProperty.OverrideDefaultValue<ValueControl>(true);
    }

    protected ValueControl() => Cursor = new Cursor(StandardCursorType.Hand);

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public int Steps { get => GetValue(StepsProperty); set => SetValue(StepsProperty, value); }
    public bool IsBipolar { get => GetValue(IsBipolarProperty); set => SetValue(IsBipolarProperty, value); }
    public IBrush? TrackBrush { get => GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }
    public IBrush? FillBrush { get => GetValue(FillBrushProperty); set => SetValue(FillBrushProperty, value); }
    public IBrush? ThumbBrush { get => GetValue(ThumbBrushProperty); set => SetValue(ThumbBrushProperty, value); }
    public IBrush? ThumbBorderBrush { get => GetValue(ThumbBorderBrushProperty); set => SetValue(ThumbBorderBrushProperty, value); }

    protected bool IsDragging => _dragging;
    protected double StepSize => Steps > 1 ? 1.0 / (Steps - 1) : 0;

    /// <summary>The value change for a pointer move (positive = up/right), before Shift's fine factor.</summary>
    protected abstract double DragDelta(Point from, Point to);

    /// <summary>Where a plain click puts the value, or null to keep it (knobs only change by dragging).</summary>
    protected virtual double? ValueAt(Point point) => null;

    protected void SetFromUser(double value)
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
        var point = e.GetPosition(this);
        bool fine = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        // A plain click may jump to the pointer; Shift+click keeps the value and only adjusts finely from there.
        _dragValue = !fine && ValueAt(point) is { } jump ? Math.Clamp(jump, 0, 1) : Value;
        SetFromUser(_dragValue);
        _last = point;
        _dragging = true;
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging)
            return;
        var point = e.GetPosition(this);
        double factor = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? FineFactor : 1;
        _dragValue = Math.Clamp(_dragValue + DragDelta(_last, point) * factor, 0, 1);
        _last = point;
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
        InvalidateVisual();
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
    public void Nudge(int direction, bool fine)
    {
        double step = StepSize > 0 ? StepSize : fine ? 0.001 : 0.01;
        SetFromUser(Value + direction * step);
    }
}
