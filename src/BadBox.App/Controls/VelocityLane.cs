using Avalonia;
using Avalonia.Input;
using Avalonia.Media;

namespace BadBox.App.Controls;

/// <summary>
/// The strip below the piano roll: one bar per note showing how loud it is. Drag up and down to set velocity;
/// sweep sideways to paint several. Dragging on a selected note changes the whole selection.
/// </summary>
public sealed class VelocityLane : RollBase
{
    public static readonly StyledProperty<IBrush?> BackgroundProperty = AvaloniaProperty.Register<VelocityLane, IBrush?>(nameof(Background));
    public static readonly StyledProperty<IBrush?> NoteBrushProperty = AvaloniaProperty.Register<VelocityLane, IBrush?>(nameof(NoteBrush));
    public static readonly StyledProperty<IBrush?> SelectedBrushProperty = AvaloniaProperty.Register<VelocityLane, IBrush?>(nameof(SelectedBrush));
    public static readonly StyledProperty<IBrush?> LabelBrushProperty = AvaloniaProperty.Register<VelocityLane, IBrush?>(nameof(LabelBrush));

    private bool _painting;

    static VelocityLane()
    {
        AffectsRender<VelocityLane>(BackgroundProperty, NoteBrushProperty, SelectedBrushProperty, LabelBrushProperty);
    }

    public VelocityLane()
    {
        Height = 48;
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
    }

    public IBrush? Background { get => GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    public IBrush? NoteBrush { get => GetValue(NoteBrushProperty); set => SetValue(NoteBrushProperty, value); }
    public IBrush? SelectedBrush { get => GetValue(SelectedBrushProperty); set => SetValue(SelectedBrushProperty, value); }
    public IBrush? LabelBrush { get => GetValue(LabelBrushProperty); set => SetValue(LabelBrushProperty, value); }

    private const double Padding = 4;

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        context.FillRectangle(Background ?? Brushes.Black, new Rect(size));
        context.DrawText(Text("VEL", 10, LabelBrush, FontWeight.Bold), new Point(8, size.Height / 2 - 7));
        if (Model is not { } model)
            return;

        double usable = size.Height - 2 * Padding;
        foreach (var note in model.Notes)
        {
            double x = XOf(note.ViewStart);
            double barHeight = Math.Max(2, usable * note.Note.Velocity);
            var rect = new Rect(x + 1, size.Height - Padding - barHeight, Math.Clamp(note.Note.Length * TickWidth - 2, 3, 8), barHeight);
            context.FillRectangle((note.IsSelected ? SelectedBrush : NoteBrush) ?? Brushes.HotPink, rect);
        }
    }

    private double VelocityAt(double y) => Math.Clamp((Bounds.Height - Padding - y) / (Bounds.Height - 2 * Padding), 0, 1);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);
        if (Model is null || p.X < KeyWidth)
            return;
        _painting = true;
        e.Pointer.Capture(this);
        Model.PaintVelocity(TickAt(p.X), VelocityAt(p.Y), startOfStroke: true);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_painting || Model is null)
            return;
        var p = e.GetPosition(this);
        Model.PaintVelocity(TickAt(p.X), VelocityAt(p.Y), startOfStroke: false);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _painting = false;
        e.Pointer.Capture(null);
    }
}
