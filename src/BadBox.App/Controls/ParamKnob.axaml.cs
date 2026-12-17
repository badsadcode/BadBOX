using Avalonia.Controls;
using BadBox.App.ViewModels;

namespace BadBox.App.Controls;

/// <summary>Knob, name and typeable value for one <see cref="ParamViewModel"/>.</summary>
public partial class ParamKnob : UserControl
{
    public ParamKnob()
    {
        InitializeComponent();
        Knob.DoubleTapped += (_, e) =>
        {
            (DataContext as ParamViewModel)?.Reset();
            e.Handled = true;
        };
        DataContextChanged += (_, _) => Caption.Text = (DataContext as ParamViewModel)?.Label.ToUpperInvariant();
    }

    public void BeginTyping() => ValueBox.BeginTyping();
}
