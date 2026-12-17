using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadBox.App.ViewModels;

/// <summary>One box in the sequence grid: which pattern a channel plays in one bar.</summary>
public sealed partial class SequenceCellViewModel(ChannelRowViewModel row, int bar, IChannelHost host)
    : ViewModelBase
{
    public ChannelRowViewModel Row { get; } = row;
    public int Bar { get; } = bar;

    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial bool IsPlaying { get; set; }

    /// <summary>Inside the shift-click range (for copy, paste and clear in the sequence).</summary>
    [ObservableProperty] public partial bool IsInRange { get; set; }

    /// <summary>0 = silence, otherwise 1-based index into the channel's patterns.</summary>
    public int PatternNumber
    {
        get => Row.Channel.Sequence[Bar];
        set
        {
            if (value == PatternNumber)
                return;
            Row.Channel.Sequence[Bar] = value;
            OnPropertyChanged();
            RefreshAppearance();
        }
    }

    public string Label => PatternNumber == 0 ? "" : PatternNumber.ToString();

    /// <summary>What the cell shows: the pattern number, or a dot for silence.</summary>
    public string Display => PatternNumber == 0 ? "·" : Label;

    /// <summary>The number takes the channel colour; the dot of an empty cell is dim.</summary>
    public IBrush NumberBrush => PatternNumber == 0 ? Row.DimBrush : Row.Brush;

    /// <summary>The coloured line under a used cell.</summary>
    public IBrush UnderlineBrush => PatternNumber == 0 ? Brushes.Transparent : new SolidColorBrush(Row.Color, 0.75);

    [RelayCommand] private void Select() => host.SelectCell(this);
    [RelayCommand] private void MakeUnique() => host.MakePatternUnique(this);
    [RelayCommand] private void InsertBar() => host.InsertBar(Bar);
    [RelayCommand] private void DeleteBar() => host.DeleteBar(Bar);

    public void RefreshAppearance()
    {
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(Display));
        OnPropertyChanged(nameof(NumberBrush));
        OnPropertyChanged(nameof(UnderlineBrush));
    }
}
