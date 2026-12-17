using CommunityToolkit.Mvvm.ComponentModel;

namespace BadBox.App.ViewModels;

/// <summary>A bar number above the sequence grid. Also shows whether the bar is inside the loop.</summary>
public sealed partial class BarHeaderViewModel(int bar) : ViewModelBase
{
    public int Bar { get; } = bar;
    public string Label => (Bar + 1).ToString("00");

    [ObservableProperty] public partial bool IsPlaying { get; set; }
    [ObservableProperty] public partial bool IsInLoop { get; set; }

    /// <summary>The bar being edited (its column is highlighted).</summary>
    [ObservableProperty] public partial bool IsSelected { get; set; }
}
