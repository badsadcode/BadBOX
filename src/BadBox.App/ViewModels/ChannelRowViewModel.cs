using System.Collections.ObjectModel;
using Avalonia.Media;
using BadBox.App.Services;
using BadBox.Core;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BadBox.App.ViewModels;

/// <summary>One row of the sequence grid: a channel's name, mute toggle and one cell per bar.</summary>
public sealed partial class ChannelRowViewModel : ViewModelBase
{
    public ChannelRowViewModel(Channel channel, int index, int barCount, ThemeManager themes, Action<SequenceCellViewModel> onSelect)
    {
        Channel = channel;
        Index = index;
        for (int bar = 0; bar < barCount; bar++)
            Cells.Add(new SequenceCellViewModel(this, bar, onSelect));
        RefreshTheme(themes);
    }

    public Channel Channel { get; }
    public int Index { get; }
    public ObservableCollection<SequenceCellViewModel> Cells { get; } = [];

    public string Name => Channel.Name;

    [ObservableProperty] public partial Color Color { get; private set; }
    [ObservableProperty] public partial IBrush Brush { get; private set; } = Brushes.Transparent;
    public IBrush EmptyCellBrush { get; private set; } = Brushes.Transparent;

    public bool Muted
    {
        get => Channel.Muted;
        set
        {
            Channel.Muted = value;
            OnPropertyChanged();
        }
    }

    public void RefreshTheme(ThemeManager themes)
    {
        Color = themes.ChannelColor(Index);
        Brush = new SolidColorBrush(Color);
        EmptyCellBrush = themes.Brush("BB.Cell.Empty");
        foreach (var cell in Cells)
            cell.RefreshAppearance();
    }
}
