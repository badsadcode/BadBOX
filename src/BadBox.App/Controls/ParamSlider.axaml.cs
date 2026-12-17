using Avalonia.Controls;
using BadBox.App.ViewModels;

namespace BadBox.App.Controls;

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
}
