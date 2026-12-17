using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BadBox.App.ViewModels;

namespace BadBox.App.Controls;

/// <summary>Shows a <see cref="ParamViewModel"/>'s value; click to type one. Used by sliders and knobs.</summary>
public partial class ParamValueBox : UserControl
{
    public static readonly StyledProperty<TextAlignment> TextAlignmentProperty =
        AvaloniaProperty.Register<ParamValueBox, TextAlignment>(nameof(TextAlignment), TextAlignment.Right);

    public ParamValueBox()
    {
        InitializeComponent();
        ValueBox.PointerPressed += (_, e) =>
        {
            BeginTyping();
            e.Handled = true;
        };
        Editor.KeyDown += OnEditorKey;
        Editor.LostFocus += (_, _) => EndTyping(commit: true);
        ApplyAlignment();
    }

    public TextAlignment TextAlignment { get => GetValue(TextAlignmentProperty); set => SetValue(TextAlignmentProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextAlignmentProperty)
            ApplyAlignment();
    }

    private void ApplyAlignment()
    {
        ValueText.TextAlignment = TextAlignment;
        Editor.HorizontalContentAlignment = TextAlignment switch
        {
            TextAlignment.Center => HorizontalAlignment.Center,
            TextAlignment.Left => HorizontalAlignment.Left,
            _ => HorizontalAlignment.Right,
        };
    }

    private ParamViewModel? Param => DataContext as ParamViewModel;

    public void BeginTyping()
    {
        if (Param is not { } param)
            return;
        Editor.Text = param.Text;
        Editor.IsVisible = true;
        ValueBox.IsVisible = false;
        Editor.Focus();
        Editor.SelectAll();
    }

    private void OnEditorKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Return)
        {
            EndTyping(commit: true);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            EndTyping(commit: false);
            e.Handled = true;
        }
    }

    private void EndTyping(bool commit)
    {
        if (!Editor.IsVisible)
            return;
        Editor.IsVisible = false; // first, so the focus change this causes doesn't commit twice
        ValueBox.IsVisible = true;
        if (commit && Param is { } param && !string.IsNullOrWhiteSpace(Editor.Text))
            param.TrySetText(Editor.Text); // unreadable input is simply ignored
    }
}
