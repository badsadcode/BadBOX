using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace BadBox.App.Controls;

/// <summary>
/// Draw a single-cycle waveform with the mouse: one column per sample of the wave, drag to paint.
/// Like the piano roll, it doesn't change data itself; it raises <see cref="WaveDrawn"/> with a new array.
/// </summary>
public sealed class WaveEditor : Control
{
    public static readonly StyledProperty<float[]?> WaveProperty =
        AvaloniaProperty.Register<WaveEditor, float[]?>(nameof(Wave));
    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        AvaloniaProperty.Register<WaveEditor, IBrush?>(nameof(Background));
    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<WaveEditor, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<IBrush?> LineBrushProperty =
        AvaloniaProperty.Register<WaveEditor, IBrush?>(nameof(LineBrush));

    private float[]? _stroke;  // the wave being painted during a drag
    private int _lastIndex = -1;

    static WaveEditor()
    {
        AffectsRender<WaveEditor>(WaveProperty, BackgroundProperty, FillProperty, LineBrushProperty);
    }

    public WaveEditor() => Cursor = new Cursor(StandardCursorType.Cross);

    /// <summary>Raised during a drag with the complete new wave (a new array each time).</summary>
    public event Action<float[]>? WaveDrawn;

    public float[]? Wave { get => GetValue(WaveProperty); set => SetValue(WaveProperty, value); }
    public IBrush? Background { get => GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        context.DrawRectangle(Background, null, new Rect(size), 6, 6);
        double middle = size.Height / 2;
        context.DrawLine(new Pen(LineBrush, 1) { DashStyle = DashStyle.Dash }, new Point(0, middle), new Point(size.Width, middle));

        if (Wave is not { Length: > 0 } wave)
            return;
        double column = size.Width / wave.Length;
        for (int i = 0; i < wave.Length; i++)
        {
            double y = middle - wave[i] * (middle - 2);
            var bar = new Rect(i * column + 1, Math.Min(y, middle), Math.Max(1, column - 2), Math.Max(1, Math.Abs(y - middle)));
            context.FillRectangle(Fill ?? Brushes.HotPink, bar);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Wave is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        _stroke = (float[])Wave.Clone();
        _lastIndex = -1;
        e.Pointer.Capture(this);
        Paint(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_stroke is not null)
            Paint(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _stroke = null;
        e.Pointer.Capture(null);
    }

    private void Paint(Point point)
    {
        var stroke = _stroke!;
        int index = Math.Clamp((int)(point.X / Bounds.Width * stroke.Length), 0, stroke.Length - 1);
        float value = (float)Math.Round(Math.Clamp(1 - 2 * point.Y / Bounds.Height, -1, 1), 2);

        // Fast drags skip columns; fill the gap with a straight line from the previous point.
        int from = _lastIndex < 0 ? index : _lastIndex;
        float fromValue = _lastIndex < 0 ? value : stroke[_lastIndex];
        int steps = Math.Abs(index - from);
        for (int s = 0; s <= steps; s++)
        {
            int i = from + Math.Sign(index - from) * s;
            stroke[i] = steps == 0 ? value : fromValue + (value - fromValue) * s / steps;
        }
        _lastIndex = index;
        WaveDrawn?.Invoke((float[])stroke.Clone());
    }
}
