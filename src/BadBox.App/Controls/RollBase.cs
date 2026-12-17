using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BadBox.App.ViewModels;

namespace BadBox.App.Controls;

/// <summary>
/// Shared plumbing for the piano roll and the strips above and below it: they all draw the same
/// <see cref="PianoRollViewModel"/> on the same horizontal scale (a key column, then ticks).
/// </summary>
public abstract class RollBase : Control
{
    /// <summary>Width of the keyboard column on the left. The ruler and velocity lane line up with it.</summary>
    public const double KeyWidth = 58;

    public static readonly StyledProperty<PianoRollViewModel?> ModelProperty =
        AvaloniaProperty.Register<RollBase, PianoRollViewModel?>(nameof(Model));

    public PianoRollViewModel? Model { get => GetValue(ModelProperty); set => SetValue(ModelProperty, value); }

    /// <summary>Horizontal pixels per tick.</summary>
    protected double TickWidth => Model is { ViewTicks: > 0 } m ? Math.Max(0.001, (Bounds.Width - KeyWidth) / m.ViewTicks) : 1;

    protected double XOf(int tick) => KeyWidth + tick * TickWidth;

    protected int TickAt(double x) => (int)Math.Floor((x - KeyWidth) / TickWidth);

    protected static FormattedText Text(string text, double size, IBrush? brush, FontWeight weight = FontWeight.Normal) =>
        new(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, weight), size, brush ?? Brushes.Gray);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ModelProperty)
        {
            if (change.OldValue is PianoRollViewModel old)
                old.Changed -= OnModelChanged;
            if (change.NewValue is PianoRollViewModel model)
                model.Changed += OnModelChanged;
            OnModelChanged();
        }
    }

    protected virtual void OnModelChanged() => InvalidateVisual();
}
