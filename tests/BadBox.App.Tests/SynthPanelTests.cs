using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using BadBox.App.ViewModels;
using BadBox.Core;

namespace BadBox.App.Tests;

/// <summary>The redesigned synth panel: wave picker, filter type buttons, CHIP / FM switch.</summary>
public class SynthPanelTests
{
    private static void Click(Harness h, Avalonia.Controls.Control control)
    {
        var centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), h.Window)!.Value;
        h.Window.MouseDown(centre, MouseButton.Left);
        h.Window.MouseUp(centre, MouseButton.Left);
        h.Pump();
    }

    private static Avalonia.Controls.RadioButton ButtonFor(Harness h, ChoiceViewModel choice) =>
        h.Window.GetVisualDescendantsOfType<Avalonia.Controls.RadioButton>().Single(b => b.DataContext == choice);

    [AvaloniaFact]
    public void Clicking_a_wave_button_picks_that_wave_and_only_it_stays_lit()
    {
        var h = new Harness();
        var editor = h.ViewModel.Editor!;
        var saw = editor.WaveChoices.Single(c => c.Name == "Saw");

        Click(h, ButtonFor(h, saw));

        Assert.Equal(Waveform.Saw, h.ViewModel.Song.Channels[0].Instrument.Waveform);
        Assert.Equal([saw], editor.WaveChoices.Where(c => c.IsSelected));
        Assert.True(ButtonFor(h, saw).IsChecked);

        Click(h, ButtonFor(h, saw)); // clicking the lit one again keeps it lit
        Assert.True(ButtonFor(h, saw).IsChecked);
        Assert.Equal(Waveform.Saw, h.ViewModel.Song.Channels[0].Instrument.Waveform);

        h.ViewModel.UndoCommand.Execute(null);
        h.Pump();
        Assert.False(ButtonFor(h, saw).IsChecked);
    }

    [AvaloniaFact]
    public void Filter_type_buttons_switch_the_filter()
    {
        var h = new Harness();
        var editor = h.ViewModel.Editor!;
        editor.Tab = EditorTab.Filter;
        h.Pump();

        Click(h, ButtonFor(h, editor.FilterChoices.Single(c => c.Name == "High-pass")));

        Assert.Equal(FilterMode.HighPass, h.ViewModel.Song.Channels[0].Instrument.Filter.Mode);
        Assert.True(editor.IsFilterOn);
    }

    [AvaloniaFact]
    public void The_chip_fm_switch_changes_the_instrument_type()
    {
        var h = new Harness();
        var editor = h.ViewModel.Editor!;
        Assert.True(editor.IsChipType);

        editor.IsFmType = true;
        Assert.Equal(InstrumentType.Fm, h.ViewModel.Song.Channels[0].Instrument.Type);
        Assert.False(editor.IsChipType);
        Assert.Equal("FM / 4 OPERATORS", editor.DisplayTitle);

        editor.IsFmType = false; // "unchecking" the lit one does nothing
        Assert.Equal(InstrumentType.Fm, h.ViewModel.Song.Channels[0].Instrument.Type);

        editor.IsChipType = true;
        Assert.Equal(InstrumentType.Chip, h.ViewModel.Song.Channels[0].Instrument.Type);
    }

    [AvaloniaFact]
    public void Switching_channel_relights_the_wave_picker()
    {
        var h = new Harness();
        var editor = h.ViewModel.Editor!;
        var bass = h.ViewModel.Channels.First(r => r.Channel.Instrument.Type == InstrumentType.Chip
                                                   && r.Channel.Instrument.Waveform != h.ViewModel.Song.Channels[0].Instrument.Waveform);

        h.ViewModel.ClickCell(bass.Cells[0], shift: false);

        var lit = editor.WaveChoices.Single(c => c.IsSelected);
        Assert.Equal(bass.Channel.Instrument.Waveform, ((Option<Waveform>)lit.Option).Value);
    }

    [AvaloniaFact]
    public void Clicking_the_open_tab_or_the_lit_type_keeps_it_lit()
    {
        var h = new Harness();
        var editor = h.ViewModel.Editor!;
        var buttons = h.Window.GetVisualDescendantsOfType<Avalonia.Controls.RadioButton>().ToList();
        var soundTab = buttons.Single(b => b.GroupName == "tab" && b.IsChecked == true);
        var chip = buttons.Single(b => b.GroupName == "type" && b.IsChecked == true);

        Click(h, soundTab);
        Click(h, chip);

        Assert.True(soundTab.IsChecked);
        Assert.True(editor.IsSoundTab);
        Assert.True(chip.IsChecked);
        Assert.Equal(InstrumentType.Chip, h.ViewModel.Song.Channels[0].Instrument.Type);
    }
}
