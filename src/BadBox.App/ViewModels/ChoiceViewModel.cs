using CommunityToolkit.Mvvm.ComponentModel;

namespace BadBox.App.ViewModels;

/// <summary>
/// One button in a row of choices (wave picker, filter type): checking it picks this option.
/// Unchecking does nothing, so exactly one stays lit, like radio buttons.
/// </summary>
public sealed class ChoiceViewModel(IOption option, Func<bool> isSelected, Action select) : ObservableObject
{
    public IOption Option { get; } = option;
    public string Name => Option.Name;
    public string? Icon => Option.Icon;

    public bool IsSelected
    {
        get => isSelected();
        set
        {
            if (value && !isSelected())
                select();
            OnPropertyChanged(); // also puts a checked button back if it was clicked "off"
        }
    }

    public void Refresh() => OnPropertyChanged(nameof(IsSelected));
}
