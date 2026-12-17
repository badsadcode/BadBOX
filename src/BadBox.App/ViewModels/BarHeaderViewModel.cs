using CommunityToolkit.Mvvm.ComponentModel;

namespace BadBox.App.ViewModels;

/// <summary>A bar number above the sequence grid.</summary>
public sealed partial class BarHeaderViewModel(int bar) : ViewModelBase
{
    public int Bar { get; } = bar;
    public string Label => (Bar + 1).ToString();

    [ObservableProperty] public partial bool IsPlaying { get; set; }
}
