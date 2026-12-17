using System.Collections.ObjectModel;
using Avalonia.Media;
using BadBox.App.Services;
using BadBox.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadBox.App.ViewModels;

/// <summary>One row of the sequence grid: a channel's name, mute/solo and one cell per bar.</summary>
public sealed partial class ChannelRowViewModel : ViewModelBase
{
    private readonly IChannelHost _host;

    public ChannelRowViewModel(Channel channel, int index, int barCount, ThemeManager themes, IChannelHost host)
    {
        Channel = channel;
        Index = index;
        _host = host;
        for (int bar = 0; bar < barCount; bar++)
            Cells.Add(new SequenceCellViewModel(this, bar, host));
        RefreshTheme(themes);
    }

    public Channel Channel { get; }
    public int Index { get; }
    public ObservableCollection<SequenceCellViewModel> Cells { get; } = [];

    [ObservableProperty] public partial Color Color { get; private set; }
    [ObservableProperty] public partial IBrush Brush { get; private set; } = Brushes.Transparent;
    public IBrush DimBrush { get; private set; } = Brushes.Gray;

    /// <summary>The channel being edited (its row is outlined).</summary>
    [ObservableProperty] public partial bool IsSelected { get; set; }

    /// <summary>"CHIP" or "FM", next to the name.</summary>
    public string TypeLabel => Channel.Instrument.Type == InstrumentType.Fm ? "FM" : "CHIP";

    /// <summary>Icon next to the name: the chip waveform, or the sound icon for FM.</summary>
    public string IconKind => Channel.Instrument.Type == InstrumentType.Fm
        ? "tab-sound"
        : ChannelEditorViewModel.WaveOptions.FirstOrDefault(o => o.Value == Channel.Instrument.Waveform)?.Icon ?? "wave-square";

    /// <summary>Call after the instrument changed (type or waveform).</summary>
    public void RefreshInstrument()
    {
        OnPropertyChanged(nameof(TypeLabel));
        OnPropertyChanged(nameof(IconKind));
    }

    public string Name
    {
        get => Channel.Name;
        set
        {
            Channel.Name = value;
            OnPropertyChanged();
            _host.ChannelSettingsChanged(this);
        }
    }

    public bool Muted
    {
        get => Channel.Muted;
        set
        {
            Channel.Muted = value;
            OnPropertyChanged();
            _host.ChannelSettingsChanged(this);
        }
    }

    public bool Solo
    {
        get => Channel.Solo;
        set
        {
            Channel.Solo = value;
            OnPropertyChanged();
            _host.ChannelSettingsChanged(this);
        }
    }

    [RelayCommand] private void Duplicate() => _host.DuplicateChannel(this);
    [RelayCommand] private void Delete() => _host.DeleteChannel(this);

    public void RefreshTheme(ThemeManager themes)
    {
        Color = themes.ChannelColor(Index);
        Brush = new SolidColorBrush(Color);
        DimBrush = themes.Brush("BB.Text.Secondary");
        foreach (var cell in Cells)
            cell.RefreshAppearance();
    }
}
