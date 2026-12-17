using Avalonia.Controls;
using BadBox.App.ViewModels;

namespace BadBox.App.Controls;

/// <summary>Name and value above a slider, for one <see cref="ParamViewModel"/>.</summary>
public partial class ParamFader : UserControl
{
    public ParamFader()
    {
        InitializeComponent();
        Slider.DoubleTapped += (_, e) =>
        {
            (DataContext as ParamViewModel)?.Reset();
            e.Handled = true;
        };
        DataContextChanged += (_, _) => Caption.Text = (DataContext as ParamViewModel)?.Label.ToUpperInvariant();
    }

    public void BeginTyping() => ValueBox.BeginTyping();
}
