using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Platform;

namespace BadBox.App.Controls;

/// <summary>One shape of an icon: filled, stroked, or both. <see cref="Id"/> is the SVG element's id (the logo uses them).</summary>
public sealed record IconPart(Geometry Geometry, bool Fill, bool Stroke, double StrokeWidth, string? Id);

/// <summary>An icon's shapes and its SVG view box (24×24 for interface icons).</summary>
public sealed record IconData(Rect ViewBox, IReadOnlyList<IconPart> Parts);

/// <summary>
/// Loads the icon SVGs from Assets/Icons (the originals are in art/icon-pack). Supports exactly what the
/// pack uses: path, circle and rect, filled or stroked, with fill/stroke/stroke-width inherited from groups.
/// Colours in the files are ignored: icons are drawn in the surrounding text colour, so themes recolour them.
/// </summary>
public static class IconLibrary
{
    private static readonly Dictionary<string, IconData> Cache = [];

    /// <summary>Icon by file name without extension, e.g. "play". Throws if the asset is missing.</summary>
    public static IconData Get(string name)
    {
        if (!Cache.TryGetValue(name, out var icon))
        {
            using var stream = AssetLoader.Open(new Uri(name.EndsWith(".svg")
                ? $"avares://BadBox/Assets/{name}"
                : $"avares://BadBox/Assets/Icons/{name}.svg"));
            Cache[name] = icon = Load(stream);
        }
        return icon;
    }

    public static IconData Load(Stream svg)
    {
        var root = XDocument.Load(svg).Root ?? throw new InvalidDataException("Empty SVG");
        var viewBox = ParseViewBox((string?)root.Attribute("viewBox"));
        var parts = new List<IconPart>();
        Walk(root, fill: "#000", stroke: "none", strokeWidth: 1, parts);
        return new IconData(viewBox, parts);
    }

    private static void Walk(XElement element, string fill, string stroke, double strokeWidth, List<IconPart> parts)
    {
        // SVG attributes inherit from the enclosing <g> unless the element sets its own.
        fill = (string?)element.Attribute("fill") ?? fill;
        stroke = (string?)element.Attribute("stroke") ?? stroke;
        if (element.Attribute("stroke-width") is { } width)
            strokeWidth = Number(width.Value);

        Geometry? geometry = element.Name.LocalName switch
        {
            "path" => Geometry.Parse((string)element.Attribute("d")!),
            "circle" => Circle(element),
            "rect" => Rectangle(element),
            _ => null,
        };
        if (geometry is not null)
            parts.Add(new IconPart(geometry, fill != "none", stroke != "none", strokeWidth, (string?)element.Attribute("id")));

        foreach (var child in element.Elements())
            Walk(child, fill, stroke, strokeWidth, parts);
    }

    private static Geometry Circle(XElement e)
    {
        double cx = Number(e, "cx"), cy = Number(e, "cy"), r = Number(e, "r");
        return new EllipseGeometry(new Rect(cx - r, cy - r, 2 * r, 2 * r));
    }

    private static Geometry Rectangle(XElement e)
    {
        var rect = new Rect(Number(e, "x"), Number(e, "y"), Number(e, "width"), Number(e, "height"));
        double rx = Number(e, "rx");
        return new RectangleGeometry(rect, rx, rx);
    }

    private static Rect ParseViewBox(string? text)
    {
        var n = (text ?? "0 0 24 24").Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Select(Number).ToArray();
        return new Rect(n[0], n[1], n[2], n[3]);
    }

    private static double Number(XElement e, string attribute) =>
        e.Attribute(attribute) is { } a ? Number(a.Value) : 0;

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
}

/// <summary>
/// Draws an icon from <see cref="IconLibrary"/> in the current text colour (Foreground inherits from the
/// button or text around it), so icons follow the theme and the accent button automatically.
/// </summary>
public class Icon : Control
{
    public static readonly StyledProperty<string?> KindProperty = AvaloniaProperty.Register<Icon, string?>(nameof(Kind));
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<Icon>();

    static Icon()
    {
        AffectsRender<Icon>(KindProperty, ForegroundProperty);
    }

    public Icon()
    {
        Width = 16;
        Height = 16;
    }

    /// <summary>Icon file name without extension, e.g. "play" for Assets/Icons/play.svg.</summary>
    public string? Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }

    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    public override void Render(DrawingContext context)
    {
        if (Kind is null)
            return;
        DrawIcon(context, IconLibrary.Get(Kind), Bounds.Size, _ => Foreground ?? Brushes.White);
    }

    /// <summary>Draws icon shapes scaled to fit <paramref name="size"/>, keeping proportions, centred.</summary>
    protected static void DrawIcon(DrawingContext context, IconData icon, Size size, Func<IconPart, IBrush> brushFor)
    {
        var box = icon.ViewBox;
        double scale = Math.Min(size.Width / box.Width, size.Height / box.Height);
        double dx = (size.Width - box.Width * scale) / 2 - box.X * scale;
        double dy = (size.Height - box.Height * scale) / 2 - box.Y * scale;
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(dx, dy)))
        {
            foreach (var part in icon.Parts)
            {
                var brush = brushFor(part);
                var pen = part.Stroke
                    ? new Pen(brush, part.StrokeWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round)
                    : null;
                context.DrawGeometry(part.Fill ? brush : null, pen, part.Geometry);
            }
        }
    }
}

/// <summary>
/// The BADBOX wordmark (Assets/logo.svg). The first three letters (ids letter-0 to letter-2) take the accent
/// colour, the rest the text colour, as the icon pack's README describes.
/// </summary>
public sealed class Logo : Icon
{
    public static readonly StyledProperty<IBrush?> AccentProperty = AvaloniaProperty.Register<Logo, IBrush?>(nameof(Accent));

    static Logo()
    {
        AffectsRender<Logo>(AccentProperty);
    }

    public Logo()
    {
        Width = 103;
        Height = 24;
    }

    public IBrush? Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    public override void Render(DrawingContext context) =>
        DrawIcon(context, IconLibrary.Get("logo.svg"), Bounds.Size,
            part => part.Id is "letter-0" or "letter-1" or "letter-2" ? Accent ?? Brushes.HotPink : Foreground ?? Brushes.White);
}
