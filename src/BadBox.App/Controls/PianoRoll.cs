using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BadBox.Core;

namespace BadBox.App.Controls;

/// <summary>
/// Draws one pattern as a grid (pitch rows × time) and turns mouse input into note edits.
/// </summary>
/// <remarks>
/// The control never changes the pattern itself. It raises <see cref="NoteAdded"/>, <see cref="NoteRemoved"/>
/// and <see cref="NoteResized"/>; whoever owns the song applies the change and hands back new <see cref="Notes"/>.
/// Time is in ticks; clicks snap to <see cref="GridTicks"/>.
/// Mouse: click empty cell = add note (drag right to lengthen), click a note = delete it,
/// click the keyboard column on the left = hear that pitch (<see cref="PitchAuditioned"/>).
/// </remarks>
public sealed class PianoRoll : Control
{
    public const int LowestPitch = 24;  // C1
    public const int HighestPitch = 96; // C7
    public const double RowHeight = 13;
    public const double KeyWidth = 44;
    private const int PitchCount = HighestPitch - LowestPitch + 1;

    public static readonly StyledProperty<ImmutableArray<Note>> NotesProperty =
        AvaloniaProperty.Register<PianoRoll, ImmutableArray<Note>>(nameof(Notes), ImmutableArray<Note>.Empty);
    public static readonly StyledProperty<int> TicksPerBarProperty =
        AvaloniaProperty.Register<PianoRoll, int>(nameof(TicksPerBar), 384);
    public static readonly StyledProperty<int> TicksPerBeatProperty =
        AvaloniaProperty.Register<PianoRoll, int>(nameof(TicksPerBeat), 96);
    public static readonly StyledProperty<int> GridTicksProperty =
        AvaloniaProperty.Register<PianoRoll, int>(nameof(GridTicks), 24);
    public static readonly StyledProperty<int> PlayheadTickProperty =
        AvaloniaProperty.Register<PianoRoll, int>(nameof(PlayheadTick), -1);

    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(Background));
    public static readonly StyledProperty<IBrush?> BlackKeyRowBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(BlackKeyRowBrush));
    public static readonly StyledProperty<IBrush?> GridLineBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(GridLineBrush));
    public static readonly StyledProperty<IBrush?> BeatLineBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(BeatLineBrush));
    public static readonly StyledProperty<IBrush?> NoteBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(NoteBrush));
    public static readonly StyledProperty<IBrush?> LabelBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(LabelBrush));
    public static readonly StyledProperty<IBrush?> PlayheadBrushProperty =
        AvaloniaProperty.Register<PianoRoll, IBrush?>(nameof(PlayheadBrush));

    private Note? _dragging;

    static PianoRoll()
    {
        AffectsRender<PianoRoll>(NotesProperty, TicksPerBarProperty, TicksPerBeatProperty, GridTicksProperty, PlayheadTickProperty,
            BackgroundProperty, BlackKeyRowBrushProperty, GridLineBrushProperty, BeatLineBrushProperty,
            NoteBrushProperty, LabelBrushProperty, PlayheadBrushProperty);
        FocusableProperty.OverrideDefaultValue<PianoRoll>(true);
    }

    public PianoRoll() => Cursor = new Cursor(StandardCursorType.Hand);

    public event Action<Note>? NoteAdded;
    public event Action<Note>? NoteRemoved;
    public event Action<Note, Note>? NoteResized;
    public event Action<int>? PitchAuditioned;

    public ImmutableArray<Note> Notes { get => GetValue(NotesProperty); set => SetValue(NotesProperty, value); }
    public int TicksPerBar { get => GetValue(TicksPerBarProperty); set => SetValue(TicksPerBarProperty, value); }
    public int TicksPerBeat { get => GetValue(TicksPerBeatProperty); set => SetValue(TicksPerBeatProperty, value); }
    /// <summary>Snap size: notes start and end on multiples of this.</summary>
    public int GridTicks { get => GetValue(GridTicksProperty); set => SetValue(GridTicksProperty, value); }
    /// <summary>Tick within the pattern being played, or -1 for none.</summary>
    public int PlayheadTick { get => GetValue(PlayheadTickProperty); set => SetValue(PlayheadTickProperty, value); }

    public IBrush? Background { get => GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    public IBrush? BlackKeyRowBrush { get => GetValue(BlackKeyRowBrushProperty); set => SetValue(BlackKeyRowBrushProperty, value); }
    public IBrush? GridLineBrush { get => GetValue(GridLineBrushProperty); set => SetValue(GridLineBrushProperty, value); }
    public IBrush? BeatLineBrush { get => GetValue(BeatLineBrushProperty); set => SetValue(BeatLineBrushProperty, value); }
    public IBrush? NoteBrush { get => GetValue(NoteBrushProperty); set => SetValue(NoteBrushProperty, value); }
    public IBrush? LabelBrush { get => GetValue(LabelBrushProperty); set => SetValue(LabelBrushProperty, value); }
    public IBrush? PlayheadBrush { get => GetValue(PlayheadBrushProperty); set => SetValue(PlayheadBrushProperty, value); }

    /// <summary>Vertical position of the top of a pitch's row. Used to scroll a pitch into view.</summary>
    public static double RowTop(int pitch) => (HighestPitch - pitch) * RowHeight;

    /// <summary>Horizontal pixels per tick.</summary>
    private double TickWidth => Math.Max(0.01, (Bounds.Width - KeyWidth) / Math.Max(1, TicksPerBar));
    private int Grid => Math.Max(1, GridTicks);

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? 800 : availableSize.Width;
        return new Size(width, PitchCount * RowHeight);
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        double tickWidth = TickWidth;
        var gridPen = new Pen(GridLineBrush, 1);
        var beatPen = new Pen(BeatLineBrush, 1);

        context.FillRectangle(Background ?? Brushes.Black, new Rect(size));

        // Rows: shade black keys, a stronger line under every C, labels for Cs in the key column.
        for (int pitch = HighestPitch; pitch >= LowestPitch; pitch--)
        {
            double y = RowTop(pitch);
            if (Pitch.IsBlackKey(pitch) && BlackKeyRowBrush is not null)
                context.FillRectangle(BlackKeyRowBrush, new Rect(0, y, size.Width, RowHeight));

            bool isC = pitch % 12 == 0;
            context.DrawLine(isC ? beatPen : gridPen, new Point(0, y + RowHeight - 0.5), new Point(size.Width, y + RowHeight - 0.5));
            if (isC)
                DrawLabel(context, Pitch.Name(pitch), new Point(8, y));
        }

        // Columns: a line per grid cell, stronger on each beat.
        for (int tick = 0; tick <= TicksPerBar; tick += Grid)
            DrawColumnLine(context, tick % TicksPerBeat == 0 ? beatPen : gridPen, tick, tickWidth, size.Height);
        // Beat lines even when the grid doesn't land on beats (e.g. triplets across a beat boundary).
        for (int tick = 0; tick <= TicksPerBar; tick += TicksPerBeat)
            DrawColumnLine(context, beatPen, tick, tickWidth, size.Height);

        if (Notes.IsDefaultOrEmpty == false)
        {
            foreach (var note in Notes)
            {
                if (note.Pitch < LowestPitch || note.Pitch > HighestPitch || note.Start >= TicksPerBar)
                    continue;
                var rect = new Rect(KeyWidth + note.Start * tickWidth + 2, RowTop(note.Pitch) + 1.5,
                                    Math.Max(4, note.Length * tickWidth - 3), RowHeight - 3);
                // Notes under the playhead light up.
                bool lit = PlayheadTick >= note.Start && PlayheadTick < note.End;
                using (context.PushOpacity(lit ? 1.0 : 0.85))
                    context.DrawRectangle(NoteBrush ?? Brushes.HotPink, null, rect, 3, 3);
            }
        }

        if (PlayheadTick >= 0 && PlayheadTick < TicksPerBar && PlayheadBrush is not null)
        {
            double x = KeyWidth + PlayheadTick * tickWidth;
            context.FillRectangle(PlayheadBrush, new Rect(x - 1, 0, 2, size.Height));
        }
    }

    private static void DrawColumnLine(DrawingContext context, Pen pen, int tick, double tickWidth, double height)
    {
        double x = Math.Round(KeyWidth + tick * tickWidth) + 0.5;
        context.DrawLine(pen, new Point(x, 0), new Point(x, height));
    }

    private void DrawLabel(DrawingContext context, string text, Point origin)
    {
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            Typeface.Default, 10, LabelBrush ?? Brushes.Gray);
        context.DrawText(formatted, new Point(origin.X, origin.Y + (RowHeight - formatted.Height) / 2));
    }

    private int TickAt(double x) => (int)Math.Floor((x - KeyWidth) / TickWidth);
    private static int PitchAt(double y) => HighestPitch - (int)Math.Floor(y / RowHeight);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var position = e.GetPosition(this);
        int tick = TickAt(position.X);
        int pitch = PitchAt(position.Y);
        if (position.X < KeyWidth && pitch >= LowestPitch && pitch <= HighestPitch)
        {
            PitchAuditioned?.Invoke(pitch);
            e.Handled = true;
            return;
        }
        if (tick < 0 || tick >= TicksPerBar || pitch < LowestPitch || pitch > HighestPitch)
            return;

        e.Handled = true;
        foreach (var note in Notes)
        {
            if (note.Covers(pitch, tick))
            {
                NoteRemoved?.Invoke(note);
                return;
            }
        }

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        int start = tick / Grid * Grid;
        var added = new Note(pitch, start, Math.Min(Grid, TicksPerBar - start));
        NoteAdded?.Invoke(added);
        _dragging = added;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging is not { } note)
            return;

        // The note ends at the grid line after the pointer, but never before its first grid cell ends.
        int tick = TickAt(e.GetPosition(this).X);
        int end = (tick / Grid + 1) * Grid;
        int length = Math.Clamp(end - note.Start, Math.Min(Grid, TicksPerBar - note.Start), TicksPerBar - note.Start);
        if (length == note.Length)
            return;
        var resized = note with { Length = length };
        NoteResized?.Invoke(note, resized);
        _dragging = resized;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = null;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = null;
    }
}
