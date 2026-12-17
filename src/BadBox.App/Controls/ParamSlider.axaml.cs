using Avalonia.Controls;
using Avalonia.Input;
using BadBox.App.ViewModels;

namespace BadBox.App.Controls;

/// <summary>Label, slider and value for one <see cref="ParamViewModel"/>. The value can be clicked and typed.</summary>
public partial class ParamSlider : UserControl
{
    public ParamSlider()
    {
        InitializeComponent();
        Slider.DoubleTapped += (_, e) =>
        {
            Param?.Reset();
            e.Handled = true;
        };
        ValueBox.PointerPressed += (_, e) =>
        {
            BeginTyping();
            e.Handled = true;
        };
        Editor.KeyDown += OnEditorKey;
        Editor.LostFocus += (_, _) => EndTyping(commit: true);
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
