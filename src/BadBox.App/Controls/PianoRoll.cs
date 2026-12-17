using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using BadBox.App.ViewModels;
using BadBox.Core;

namespace BadBox.App.Controls;

/// <summary>
/// Draws the notes of one or more bars as a grid (pitch rows × time) and passes mouse input to
/// <see cref="PianoRollViewModel"/>, converted to ticks and pitches. All editing logic lives there.
/// </summary>
/// <remarks>
/// Mouse: click empty = add a note (drag right to lengthen); click a note = select (drag to move,
/// grab its right end to resize, Ctrl+drag to copy); Shift+click = add to selection; Shift+drag on
/// empty = box select; right-click = delete (drag to erase several). Keyboard column: click to hear a pitch.
/// Ctrl+mouse wheel: taller or shorter rows.
/// </remarks>
public sealed class PianoRoll : RollBase
{
    public const int LowestPitch = PianoRollViewModel.LowestPitch;
    public const int HighestPitch = PianoRollViewModel.HighestPitch;

    public static readonly StyledProperty<double> RowHeightProperty =
        AvaloniaProperty.Register<PianoRoll, double>(nameof(RowHeight), 13);
    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(Background));
    public static readonly StyledProperty<IBrush?> BlackKeyRowBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(BlackKeyRowBrush));
    public static readonly StyledProperty<IBrush?> ScaleRootBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(ScaleRootBrush));
    public static readonly StyledProperty<IBrush?> GridLineBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(GridLineBrush));
    public static readonly StyledProperty<IBrush?> BeatLineBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(BeatLineBrush));
    public static readonly StyledProperty<IBrush?> BarLineBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(BarLineBrush));
    public static readonly StyledProperty<IBrush?> NoteBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(NoteBrush));
    public static readonly StyledProperty<IBrush?> SelectedOutlineBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(SelectedOutlineBrush));
    public static readonly StyledProperty<IBrush?> LabelBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(LabelBrush));
    public static readonly StyledProperty<IBrush?> WhiteKeyBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(WhiteKeyBrush));
    public static readonly StyledProperty<IBrush?> BlackKeyBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(BlackKeyBrush));
    public static readonly StyledProperty<IBrush?> PlayheadBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(PlayheadBrush));
    public static readonly StyledProperty<IBrush?> CursorBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(CursorBrush));

    private bool _pressed;

    static PianoRoll()
    {
        AffectsRender<PianoRoll>(BackgroundProperty, BlackKeyRowBrushProperty, ScaleRootBrushProperty, GridLineBrushProperty,
            BeatLineBrushProperty, BarLineBrushProperty, NoteBrushProperty, SelectedOutlineBrushProperty, LabelBrushProperty,
            WhiteKeyBrushProperty, BlackKeyBrushProperty,
            PlayheadBrushProperty, CursorBrushProperty, RowHeightProperty);
        AffectsMeasure<PianoRoll>(RowHeightProperty);
        FocusableProperty.OverrideDefaultValue<PianoRoll>(true);
    }

    public PianoRoll() => Cursor = new Cursor(StandardCursorType.Hand);

    /// <summary>Raised when the keyboard column is clicked: the host plays that pitch.</summary>
    public event Action<int>? PitchAuditioned;

    /// <summary>Raised on any press inside the roll (the window uses it to route shortcuts to the roll).</summary>
    public event Action? Activated;

    public double RowHeight { get => GetValue(RowHeightProperty); set => SetValue(RowHeightProperty, value); }
    public IBrush? Background { get => GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    public IBrush? BlackKeyRowBrush { get => GetValue(BlackKeyRowBrushProperty); set => SetValue(BlackKeyRowBrushProperty, value); }
    public IBrush? ScaleRootBrush { get => GetValue(ScaleRootBrushProperty); set => SetValue(ScaleRootBrushProperty, value); }
    public IBrush? GridLineBrush { get => GetValue(GridLineBrushProperty); set => SetValue(GridLineBrushProperty, value); }
    public IBrush? BeatLineBrush { get => GetValue(BeatLineBrushProperty); set => SetValue(BeatLineBrushProperty, value); }
    public IBrush? BarLineBrush { get => GetValue(BarLineBrushProperty); set => SetValue(BarLineBrushProperty, value); }
    public IBrush? NoteBrush { get => GetValue(NoteBrushProperty); set => SetValue(NoteBrushProperty, value); }
    public IBrush? SelectedOutlineBrush { get => GetValue(SelectedOutlineBrushProperty); set => SetValue(SelectedOutlineBrushProperty, value); }
    public IBrush? LabelBrush { get => GetValue(LabelBrushProperty); set => SetValue(LabelBrushProperty, value); }
    /// <summary>The keyboard drawn in the key column. Without these brushes the column only shows note names.</summary>
    public IBrush? WhiteKeyBrush { get => GetValue(WhiteKeyBrushProperty); set => SetValue(WhiteKeyBrushProperty, value); }
    public IBrush? BlackKeyBrush { get => GetValue(BlackKeyBrushProperty); set => SetValue(BlackKeyBrushProperty, value); }
    public IBrush? PlayheadBrush { get => GetValue(PlayheadBrushProperty); set => SetValue(PlayheadBrushProperty, value); }
    public IBrush? CursorBrush { get => GetValue(CursorBrushProperty); set => SetValue(CursorBrushProperty, value); }

    /// <summary>Vertical position of the top of a pitch's row.</summary>
    public double RowTop(int pitch) => (HighestPitch - pitch) * RowHeight;

    private int PitchAt(double y) => HighestPitch - (int)Math.Floor(y / RowHeight);

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? 800 : availableSize.Width;
        return new Size(width, PianoRollViewModel.PitchCount * RowHeight);
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        context.FillRectangle(Background ?? Brushes.Black, new Rect(size));
        if (Model is not { } model)
            return;

        var gridPen = new Pen(GridLineBrush, 1);
        var beatPen = new Pen(BeatLineBrush, 1);
        var barPen = new Pen(BarLineBrush ?? BeatLineBrush, 2);
        bool useScale = model.Scale != ScaleType.Chromatic;

        // Rows: with a scale, shade notes outside it and tint the key note; without, shade black keys.
        for (int pitch = HighestPitch; pitch >= LowestPitch; pitch--)
        {
            double y = RowTop(pitch);
            bool shade = useScale ? !Scales.Contains(model.Scale, model.Key, pitch) : Pitch.IsBlackKey(pitch);
            if (shade && BlackKeyRowBrush is not null)
                context.FillRectangle(BlackKeyRowBrush, new Rect(0, y, size.Width, RowHeight));
            if (useScale && Scales.IsRoot(model.Key, pitch) && ScaleRootBrush is not null)
                using (context.PushOpacity(0.18))
                    context.FillRectangle(ScaleRootBrush, new Rect(0, y, size.Width, RowHeight));

            bool isC = pitch % 12 == 0;
            context.DrawLine(isC ? beatPen : gridPen, new Point(0, y + RowHeight - 0.5), new Point(size.Width, y + RowHeight - 0.5));
        }

        DrawKeys(context, model, useScale);

        // Columns: grid lines, beat lines, and strong bar lines between bars.
        double height = size.Height;
        for (int tick = 0; tick <= model.ViewTicks; tick += Math.Max(1, model.GridTicks))
            VerticalLine(context, gridPen, tick, height);
        for (int tick = 0; tick <= model.ViewTicks; tick += model.TicksPerBeat)
            VerticalLine(context, beatPen, tick, height);
        for (int tick = model.TicksPerBar; tick < model.ViewTicks; tick += model.TicksPerBar)
            VerticalLine(context, barPen, tick, height);

        // Notes: dimmer when quieter (velocity); selected ones get an outline.
        var outline = new Pen(SelectedOutlineBrush ?? Brushes.White, 2);
        foreach (var note in model.Notes)
        {
            if (note.Note.Pitch < LowestPitch || note.Note.Pitch > HighestPitch)
                continue;
            var rect = new Rect(XOf(note.ViewStart) + 1.5, RowTop(note.Note.Pitch) + 1.5,
                                Math.Max(4, note.Note.Length * TickWidth - 3), Math.Max(2, RowHeight - 3));
            bool lit = model.PlayheadTick >= note.ViewStart && model.PlayheadTick < note.ViewEnd;
            using (context.PushOpacity(lit ? 1.0 : 0.3 + 0.6 * note.Note.Velocity))
                context.DrawRectangle(NoteBrush ?? Brushes.HotPink, null, rect, 3, 3);
            if (note.IsSelected)
                context.DrawRectangle(null, outline, rect.Inflate(0.5), 3, 3);
        }

        if (model.Box is { } box)
        {
            var rect = new Rect(XOf(box.StartTick), RowTop(box.HighPitch), (box.EndTick - box.StartTick) * TickWidth,
                                (box.HighPitch - box.LowPitch + 1) * RowHeight);
            using (context.PushOpacity(0.15))
                context.FillRectangle(SelectedOutlineBrush ?? Brushes.White, rect);
            context.DrawRectangle(null, new Pen(SelectedOutlineBrush ?? Brushes.White, 1) { DashStyle = DashStyle.Dash }, rect);
        }

        if (model.CursorTick >= 0 && CursorBrush is not null)
            context.DrawLine(new Pen(CursorBrush, 1.5) { DashStyle = DashStyle.Dash },
                new Point(XOf(model.CursorTick), 0), new Point(XOf(model.CursorTick), height));

        if (model.PlayheadTick >= 0 && PlayheadBrush is not null)
            context.FillRectangle(PlayheadBrush, new Rect(XOf(model.PlayheadTick) - 1, 0, 2, height));
    }

    private void VerticalLine(DrawingContext context, Pen pen, int tick, double height)
    {
        double x = Math.Round(XOf(tick)) + 0.5;
        context.DrawLine(pen, new Point(x, 0), new Point(x, height));
    }

    // ---- Input: convert to ticks/pitches and hand over to the model ----

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Model is not { } model)
            return;
        Focus();
        Activated?.Invoke();
        var position = e.GetPosition(this);
        int pitch = PitchAt(position.Y);
        e.Handled = true;

        if (position.X < KeyWidth)
        {
            if (pitch >= LowestPitch && pitch <= HighestPitch)
                PitchAuditioned?.Invoke(pitch);
            return;
        }

        var properties = e.GetCurrentPoint(this).Properties;
        int edgeTicks = (int)Math.Ceiling(6 / TickWidth); // grabbing within 6 px of a note's end resizes it
        model.PointerDown(TickAt(position.X), pitch, properties.IsRightButtonPressed,
            shift: e.KeyModifiers.HasFlag(KeyModifiers.Shift),
            ctrl: e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta),
            edgeTicks);
        _pressed = true;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Model is not { } model)
            return;
        var position = e.GetPosition(this);
        if (_pressed)
        {
            model.PointerMove(TickAt(position.X), PitchAt(position.Y));
            return;
        }

        // Hover feedback: a resize cursor near a note's end, a move cursor over a note.
        int tick = TickAt(position.X), pitch = PitchAt(position.Y);
        var hover = model.Notes.FirstOrDefault(n => n.Note.Pitch == pitch && tick >= n.ViewStart && tick < n.ViewEnd);
        Cursor = hover is null || position.X < KeyWidth
            ? new Cursor(StandardCursorType.Hand)
            : new Cursor(XOf(hover.ViewEnd) - position.X < 6 ? StandardCursorType.SizeWestEast : StandardCursorType.SizeAll);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_pressed)
            return;
        _pressed = false;
        e.Pointer.Capture(null);
        Model?.PointerUp();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_pressed)
        {
            _pressed = false;
            Model?.PointerUp();
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            RowHeight = Math.Clamp(RowHeight + Math.Sign(e.Delta.Y), 8, 24);
            e.Handled = true;
            return;
        }
        base.OnPointerWheelChanged(e);
    }

    /// <summary>
    /// The key column: a little piano keyboard (one row per key), with the C keys and the scale's key note named.
    /// Clicking a key plays it (see the pointer handling).
    /// </summary>
    private void DrawKeys(DrawingContext context, PianoRollViewModel model, bool useScale)
    {
        double width = KeyWidth - 4;
        var separator = new Pen(BlackKeyBrush ?? Brushes.Black, 1);
        for (int pitch = HighestPitch; pitch >= LowestPitch; pitch--)
        {
            double y = RowTop(pitch);
            bool black = Pitch.IsBlackKey(pitch);
            if (WhiteKeyBrush is not null)
            {
                context.FillRectangle(WhiteKeyBrush, new Rect(0, y, width, RowHeight));
                if (black && BlackKeyBrush is not null)
                    context.DrawRectangle(BlackKeyBrush, null, new Rect(0, y + 1, width * 0.6, RowHeight - 2), 0, 2);
                // A line between neighbouring white keys (E|F and B|C), and under every key.
                context.DrawLine(separator, new Point(black ? width * 0.6 : 0, y + RowHeight - 0.5), new Point(width, y + RowHeight - 0.5));
            }

            bool named = pitch % 12 == 0 || (useScale && Scales.IsRoot(model.Key, pitch) && RowHeight >= 11);
            if (named)
            {
                var label = Text(Pitch.Name(pitch), Math.Min(9, RowHeight - 2), WhiteKeyBrush is null ? LabelBrush : BlackKeyBrush,
                    FontWeight.Bold);
                double x = WhiteKeyBrush is null ? 8 : width - label.Width - 3;
                context.DrawText(label, new Point(x, y + (RowHeight - label.Height) / 2));
            }
        }
    }
}
