using Avalonia.Controls;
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
            (DataContext as ParamViewModel)?.Reset();
            e.Handled = true;
        };
    }

    public void BeginTyping() => ValueBox.BeginTyping();
}
