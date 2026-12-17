using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace BadBox.App.Controls;

/// <summary>
/// One readout on the song display: a small label over big digits ("BPM / 112").
/// Editable fields change by dragging up/down, the mouse wheel (Shift: ×10) or arrow keys,
/// and double-click lets you type a number. Read-only fields just show <see cref="Text"/>.
/// </summary>
public sealed class LcdField : UserControl
{
    public static readonly StyledProperty<string?> LabelProperty = AvaloniaProperty.Register<LcdField, string?>(nameof(Label));
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<LcdField, string?>(nameof(Text));
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<LcdField, double>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<double> MinimumProperty = AvaloniaProperty.Register<LcdField, double>(nameof(Minimum));
    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<LcdField, double>(nameof(Maximum), 999);
    public static readonly StyledProperty<string> FormatProperty = AvaloniaProperty.Register<LcdField, string>(nameof(Format), "0");
    public static readonly StyledProperty<bool> IsEditableProperty = AvaloniaProperty.Register<LcdField, bool>(nameof(IsEditable));

    /// <summary>Pixels of vertical mouse travel per unit.</summary>
    public const double PixelsPerStep = 6;

    private readonly TextBlock _label = new() { FontSize = 9, FontWeight = FontWeight.Bold, LetterSpacing = 1.5 };
    private readonly TextBlock _digits = new() { FontSize = 24, FontWeight = FontWeight.Bold };
    private readonly TextBox _editor = new() { IsVisible = false, FontSize = 18, Padding = new Thickness(2, 0), MinHeight = 28, MinWidth = 64 };
    private bool _dragging;
    private double _dragStartY, _dragStartValue;

    public LcdField()
    {
        _label.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BB.Lcd.Label"));
        _digits.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BB.Lcd.Text"));
        _label.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("BB.Font.Mono"));
        _digits.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("BB.Font.Mono"));
        _editor.Bind(TextBox.FontFamilyProperty, this.GetResourceObservable("BB.Font.Mono"));
        Content = new Panel
        {
            Background = Brushes.Transparent, // whole field grabbable
            Children =
            {
                new StackPanel { Spacing = 0, Children = { _label, _digits } },
                _editor,
            },
        };
        _editor.VerticalAlignment = VerticalAlignment.Bottom;
        _editor.KeyDown += OnEditorKey;
        _editor.LostFocus += (_, _) => EndTyping(commit: true);
        Focusable = true;
        Refresh();
    }

    public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    /// <summary>What a read-only field shows.</summary>
    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    /// <summary>Number format for an editable field's value, e.g. "00" shows 4 as 04.</summary>
    public string Format { get => GetValue(FormatProperty); set => SetValue(FormatProperty, value); }
    public bool IsEditable { get => GetValue(IsEditableProperty); set => SetValue(IsEditableProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsEditableProperty)
            Cursor = IsEditable ? new Cursor(StandardCursorType.SizeNorthSouth) : null;
        Refresh();
    }

    private void Refresh()
    {
        _label.Text = Label;
        _digits.Text = IsEditable ? Value.ToString(Format, System.Globalization.CultureInfo.InvariantCulture) : Text;
    }

    private void SetFromUser(double value)
    {
        value = Math.Clamp(Math.Round(value), Minimum, Maximum);
        if (value != Value)
            Value = value;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsEditable || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        if (e.ClickCount == 2)
        {
            BeginTyping();
            e.Handled = true;
            return;
        }
        Focus();
        _dragging = true;
        _dragStartY = e.GetPosition(this).Y;
        _dragStartValue = Value;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging)
            SetFromUser(_dragStartValue + Math.Round((_dragStartY - e.GetPosition(this).Y) / PixelsPerStep));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        double notches = e.Delta.Y != 0 ? e.Delta.Y : e.Delta.X;
        if (!IsEditable || notches == 0)
            return;
        SetFromUser(Value + Math.Sign(notches) * (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 10 : 1));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int direction = e.Key switch { Key.Up => 1, Key.Down => -1, _ => 0 };
        if (!IsEditable || direction == 0 || e.Source == _editor)
            return;
        SetFromUser(Value + direction * (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 10 : 1));
        e.Handled = true;
    }

    public void BeginTyping()
    {
        _editor.Text = _digits.Text;
        _editor.IsVisible = true;
        _digits.Opacity = 0;
        _editor.Focus();
        _editor.SelectAll();
    }

    private void OnEditorKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Return)
            EndTyping(commit: true);
        else if (e.Key == Key.Escape)
            EndTyping(commit: false);
        else
            return;
        e.Handled = true;
    }

    private void EndTyping(bool commit)
    {
        if (!_editor.IsVisible)
            return;
        _editor.IsVisible = false;
        _digits.Opacity = 1;
        if (commit && double.TryParse(_editor.Text?.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double typed))
            SetFromUser(typed);
    }
}
