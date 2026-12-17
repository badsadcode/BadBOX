using BadBox.Core;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BadBox.App.ViewModels;

/// <summary>One FM operator's sliders. Whether it's heard (carrier) or shapes another (modulator) depends on the algorithm.</summary>
public sealed partial class FmOperatorViewModel(int index, ParamViewModel ratio, ParamViewModel level, ParamViewModel decay,
    Func<Channel> channel) : ObservableObject
{
    public int Index { get; } = index;
    public ParamViewModel Ratio { get; } = ratio;
    public ParamViewModel Level { get; } = level;
    public ParamViewModel Decay { get; } = decay;

    public bool IsCarrier => FmSettings.IsCarrier(channel().Instrument.Fm.Algorithm, Index);
    /// <summary>"OP 1" for the narrow label column; <see cref="Title"/> says what it does.</summary>
    public string ShortTitle => $"OP {Index + 1}";

    /// <summary>"HEARD" (a carrier) or "MOD" (shapes another operator).</summary>
    public string RoleText => IsCarrier ? "HEARD" : "MOD";

    public string Title => $"OPERATOR {Index + 1} · {(IsCarrier ? "HEARD" : "MODULATOR")}";

    public void Refresh()
    {
        Ratio.Refresh();
        Level.Refresh();
        Decay.Refresh();
        OnPropertyChanged(nameof(IsCarrier));
        OnPropertyChanged(nameof(RoleText));
        OnPropertyChanged(nameof(Title));
    }
}
