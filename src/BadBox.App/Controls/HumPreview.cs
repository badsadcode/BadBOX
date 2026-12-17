using Avalonia;
using Avalonia.Media;
using BadBox.Audio.Transcription;
using BadBox.Core;

namespace BadBox.App.Controls;

/// <summary>
/// What the transcription heard: the raw pitch curve as dots, and the notes it decided on as bars over it,
/// with their names. Lets you see why a note came out the way it did.
/// </summary>
public sealed class HumPreview : Avalonia.Controls.Control
{
    public static readonly StyledProperty<Transcription?> ResultProperty =
        AvaloniaProperty.Register<HumPreview, Transcription?>(nameof(Result));
    public static readonly StyledProperty<IBrush?> BackgroundProperty = AvaloniaProperty.Register<HumPreview, IBrush?>(nameof(Background));
    public static readonly StyledProperty<IBrush?> CurveBrushProperty = AvaloniaProperty.Register<HumPreview, IBrush?>(nameof(CurveBrush));
    public static readonly StyledProperty<IBrush?> NoteBrushProperty = AvaloniaProperty.Register<HumPreview, IBrush?>(nameof(NoteBrush));
    public static readonly StyledProperty<IBrush?> LineBrushProperty = AvaloniaProperty.Register<HumPreview, IBrush?>(nameof(LineBrush));
    public static readonly StyledProperty<IBrush?> TextBrushProperty = AvaloniaProperty.Register<HumPreview, IBrush?>(nameof(TextBrush));

    static HumPreview()
    {
        AffectsRender<HumPreview>(ResultProperty, BackgroundProperty, CurveBrushProperty, NoteBrushProperty, LineBrushProperty, TextBrushProperty);
    }

    public Transcription? Result { get => GetValue(ResultProperty); set => SetValue(ResultProperty, value); }
    public IBrush? Background { get => GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    public IBrush? CurveBrush { get => GetValue(CurveBrushProperty); set => SetValue(CurveBrushProperty, value); }
    public IBrush? NoteBrush { get => GetValue(NoteBrushProperty); set => SetValue(NoteBrushProperty, value); }
    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public IBrush? TextBrush { get => GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        context.DrawRectangle(Background, null, new Rect(size), 6, 6);
        if (Result is not { Frames.Count: > 0 } result)
            return;

        var voiced = result.Frames.Where(f => f.IsVoiced).Select(f => f.MidiPitch).ToList();
        if (voiced.Count == 0)
            return;
        double low = Math.Floor(Math.Min(voiced.Min(), result.Notes.Select(n => (double)n.Pitch).DefaultIfEmpty(99).Min())) - 2;
        double high = Math.Ceiling(Math.Max(voiced.Max(), result.Notes.Select(n => (double)n.Pitch).DefaultIfEmpty(0).Max())) + 2;
        double seconds = result.Frames[^1].Time + 0.05;
        double X(double t) => 8 + t / seconds * (size.Width - 16);
        double Y(double pitch) => 8 + (high - pitch) / (high - low) * (size.Height - 16);
        double row = (size.Height - 16) / (high - low);

        // A faint line for every C, so the pitch scale reads.
        for (int c = (int)Math.Ceiling(low / 12) * 12; c <= high; c += 12)
            context.DrawLine(new Pen(LineBrush, 1), new Point(8, Y(c)), new Point(size.Width - 8, Y(c)));

        foreach (var note in result.Notes)
        {
            var rect = new Rect(X(note.Start), Y(note.Pitch + 0.5), Math.Max(3, X(note.End) - X(note.Start)), Math.Max(3, row));
            using (context.PushOpacity(0.35 + 0.5 * note.Velocity))
                context.DrawRectangle(NoteBrush, null, rect, 3, 3);
            if (rect.Width > 22)
            {
                var label = new FormattedText(Pitch.Name(note.Pitch), System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, Typeface.Default, 10, TextBrush);
                context.DrawText(label, new Point(rect.X + 2, rect.Y - label.Height - 1));
            }
        }

        // The raw pitch curve on top: what was actually sung, before rounding.
        foreach (var frame in result.Frames)
            if (frame.IsVoiced)
                context.FillRectangle(CurveBrush ?? Brushes.White, new Rect(X(frame.Time) - 1, Y(frame.MidiPitch) - 1, 2, 2));
    }
}
