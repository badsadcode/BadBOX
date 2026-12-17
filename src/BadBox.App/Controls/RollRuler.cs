using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace BadBox.App.Controls;

/// <summary>
/// The strip above the piano roll: bar numbers and pattern numbers ("shared" when other bars use the same
/// pattern, so editing here changes those too), the paste cursor, and the playhead. Click to place the cursor.
/// </summary>
public sealed class RollRuler : RollBase
{
    public static readonly StyledProperty<IBrush?> TextBrushProperty = AvaloniaProperty.Register<RollRuler, IBrush?>(nameof(TextBrush));
    public static readonly StyledProperty<IBrush?> DimTextBrushProperty = AvaloniaProperty.Register<RollRuler, IBrush?>(nameof(DimTextBrush));
    public static readonly StyledProperty<IBrush?> AccentBrushProperty = AvaloniaProperty.Register<RollRuler, IBrush?>(nameof(AccentBrush));
    public static readonly StyledProperty<IBrush?> LineBrushProperty = AvaloniaProperty.Register<RollRuler, IBrush?>(nameof(LineBrush));

    static RollRuler()
    {
        AffectsRender<RollRuler>(TextBrushProperty, DimTextBrushProperty, AccentBrushProperty, LineBrushProperty);
    }

    public RollRuler()
    {
        Height = 24;
        Cursor = new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(this, "Click to place the cursor (where Paste and step input put notes)");
    }

    public IBrush? TextBrush { get => GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }
    public IBrush? DimTextBrush { get => GetValue(DimTextBrushProperty); set => SetValue(DimTextBrushProperty, value); }
    public IBrush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }

    public override void Render(DrawingContext context)
    {
        if (Model is not { } model)
            return;
        double height = Bounds.Height;
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size)); // so clicks anywhere are caught

        foreach (var bar in model.Bars)
        {
            double x = XOf(bar.ViewStart);
            context.DrawLine(new Pen(LineBrush, 1), new Point(x, 4), new Point(x, height));
            var title = Text($"{bar.Bar + 1}", 11, TextBrush, FontWeight.Bold);
            context.DrawText(title, new Point(x + 6, 4));
            string pattern = bar.PatternNumber == 0 ? "empty" : $"pattern {bar.PatternNumber}{(bar.IsShared ? " · shared" : "")}";
            context.DrawText(Text(pattern, 10, bar.IsShared ? AccentBrush : DimTextBrush), new Point(x + 12 + title.Width, 5));
        }

        if (model.CursorTick >= 0 && AccentBrush is not null)
        {
            // A small downward triangle marking the cursor.
            double x = XOf(model.CursorTick);
            var triangle = new StreamGeometry();
            using (var g = triangle.Open())
            {
                g.BeginFigure(new Point(x - 5, height - 8), true);
                g.LineTo(new Point(x + 5, height - 8));
                g.LineTo(new Point(x, height - 1));
                g.EndFigure(true);
            }
            context.DrawGeometry(AccentBrush, null, triangle);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var x = e.GetPosition(this).X;
        if (Model is { } model && x >= KeyWidth)
        {
            model.SetCursor(TickAt(x));
            e.Handled = true;
        }
    }
}
