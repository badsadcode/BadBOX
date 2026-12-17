using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using BadBox.App.Controls;
using BadBox.App.Services;
using BadBox.App.ViewModels;
using BadBox.Core;

namespace BadBox.App.Tests;

public class InstrumentPanelTests
{
    private static string Json(Instrument instrument) => SongSerializer.InstrumentToJson(instrument);

    private static IEnumerable<ParamViewModel> AllParams(ChannelEditorViewModel editor) =>
        typeof(ChannelEditorViewModel).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType == typeof(ParamViewModel))
            .Select(p => (ParamViewModel)p.GetValue(editor)!)
            .Concat(editor.Operators.SelectMany(o => (ParamViewModel[])[o.Ratio, o.Level, o.Decay]));

    [AvaloniaFact]
    public void Every_slider_edits_the_instrument_and_undo_restores_it_exactly()
    {
        var h = new Harness();
        var editor = h.ViewModel.Editor!;
        var channel = editor.Channel;
        string original = Json(channel.Instrument);
        var (volume, pan) = (channel.Volume, channel.Pan);
        var parameters = AllParams(editor).ToList();
        Assert.True(parameters.Count > 40, $"only {parameters.Count} parameters found");

        int edits = 0;
        foreach (var param in parameters)
        {
            foreach (double position in (double[])[0, 1])
            {
                bool changed = Math.Abs(param.Position - position) > 1e-6;
                param.Position = position;
                Assert.Equal(position, param.Position, 3);
                if (changed) edits++;
            }
        }
        Assert.NotEqual(original, Json(channel.Instrument));

        while (h.ViewModel.History.CanUndo)
            h.ViewModel.UndoCommand.Execute(null);

        Assert.Equal(original, Json(channel.Instrument));
        Assert.Equal((volume, pan), (channel.Volume, channel.Pan));
        Assert.True(edits > 40);
    }

    [AvaloniaFact]
    public void Clicking_around_channels_with_mixed_instruments_changes_nothing()
    {
        var h = new Harness();
        h.ViewModel.SelectCell(h.Cell(1, 0));
        h.ViewModel.ApplyPreset(BuiltInPresets.All.First(p => p.Name == "E-Piano"));
        h.ViewModel.SelectCell(h.Cell(3, 0));
        h.ViewModel.ApplyPreset(BuiltInPresets.All.First(p => p.Name == "Space Echo"));
        h.ViewModel.History.Clear();
        var before = h.ViewModel.Song.Channels.Select(c => Json(c.Instrument)).ToArray();

        foreach (var tab in Enum.GetValues<EditorTab>())
        {
            h.ViewModel.Editor!.Tab = tab;
            foreach (int channel in (int[])[0, 1, 2, 3, 1, 3, 0])
            {
                h.ViewModel.SelectCell(h.Cell(channel, 0));
                h.Pump();
            }
        }

        Assert.Equal(before, h.ViewModel.Song.Channels.Select(c => Json(c.Instrument)).ToArray());
        Assert.False(h.ViewModel.History.CanUndo);
    }

    [AvaloniaFact]
    public void Loading_a_preset_is_one_undo_step_and_is_heard()
    {
        var h = new Harness();
        var channel = h.ViewModel.Song.Channels[0];
        var before = channel.Instrument;

        h.ViewModel.ApplyPreset(BuiltInPresets.All.First(p => p.Name == "Bell"));

        Assert.Equal(InstrumentType.Fm, channel.Instrument.Type);
        Assert.True(h.ViewModel.Editor!.IsFm);
        Assert.True(h.Output.PullPeak() > 0.01f);

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Same(before, channel.Instrument);
        Assert.False(h.ViewModel.Editor.IsFm);
    }

    [AvaloniaFact]
    public void Double_click_resets_a_slider_to_its_default()
    {
        var h = new Harness();
        var cutoff = h.ViewModel.Editor!.Cutoff;
        cutoff.SetValue(300);

        cutoff.Reset();

        Assert.Equal(2000, cutoff.Value);
    }

    [AvaloniaFact]
    public void Stepped_sliders_only_land_on_valid_values()
    {
        var h = new Harness();
        var editor = h.ViewModel.Editor!;

        editor.Operators[1].Ratio.Position = 0.37;
        editor.DelayTime.Position = 0.6;
        editor.UnisonVoices.Position = 0.8; // 4 steps: 0.8 × 3 = 2.4 → 3rd step = 3 voices

        Assert.Contains(editor.Operators[1].Ratio.Value, FmSettings.Ratios);
        Assert.Contains(editor.DelayTime.Value, DelaySettings.BeatChoices);
        Assert.Equal(3, h.ViewModel.Song.Channels[0].Instrument.Unison.Voices);
    }

    [AvaloniaFact]
    public void Fm_operator_titles_follow_the_algorithm()
    {
        var h = new Harness();
        var editor = h.ViewModel.Editor!;
        editor.Type = ChannelEditorViewModel.TypeOptions.First(o => o.Value == InstrumentType.Fm);

        editor.Algorithm = ChannelEditorViewModel.AlgorithmOptions.First(o => o.Value == FmAlgorithm.TwoPairs);

        Assert.Equal([true, false, true, false], editor.Operators.Select(o => o.IsCarrier));
        Assert.StartsWith("OPERATOR 3 · HEARD", editor.Operators[2].Title);
    }

    [AvaloniaFact]
    public void Drawing_on_the_wave_editor_changes_the_wave_in_one_undo_step()
    {
        var h = new Harness();
        var editor = h.ViewModel.Editor!;
        editor.Wave = ChannelEditorViewModel.WaveOptions.First(o => o.Value == Waveform.Custom);
        h.ViewModel.History.Clear();
        float[] original = editor.CustomWave;
        h.Pump();
        var pad = h.Window.FindControl<WaveEditor>("WaveEditor")!;
        Point At(double x, double y) => pad.TranslatePoint(new Point(pad.Bounds.Width * x, pad.Bounds.Height * y), h.Window)!.Value;

        h.Window.MouseDown(At(0.02, 0.05), MouseButton.Left);
        h.Window.MouseMove(At(0.5, 0.05));
        h.Window.MouseMove(At(0.98, 0.95));
        h.Window.MouseUp(At(0.98, 0.95), MouseButton.Left);
        h.Pump();

        float[] drawn = h.ViewModel.Song.Channels[0].Instrument.CustomWave;
        Assert.True(drawn[0] > 0.8f && drawn[^1] < -0.8f);
        Assert.Equal(Instrument.CustomWaveLength, drawn.Length);

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Equal(original, h.ViewModel.Song.Channels[0].Instrument.CustomWave);
    }

    [AvaloniaFact]
    public void Tabs_show_one_section_at_a_time()
    {
        var h = new Harness();
        var editor = h.ViewModel.Editor!;

        editor.IsFilterTab = true;

        Assert.Equal(EditorTab.Filter, editor.Tab);
        Assert.False(editor.IsSoundTab);
        Assert.True(editor.IsFilterTab);
    }

    [AvaloniaFact]
    public void Preset_menu_lists_categories_and_applies_a_preset()
    {
        var h = new Harness();
        var button = h.Window.FindControl<Button>("PresetButton")!;
        var menu = (MenuFlyout)button.Flyout!;
        menu.ShowAt(button);
        h.Pump();

        var categories = menu.Items.OfType<MenuItem>().Select(i => i.Header as string).ToList();
        Assert.Contains("Drums", categories);
        Assert.Contains("Bass", categories);

        var drums = menu.Items.OfType<MenuItem>().First(i => Equals(i.Header, "Drums"));
        var kick = drums.Items.OfType<MenuItem>().First(i => Equals(i.Header, "Kick"));
        kick.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        menu.Hide();

        Assert.Equal(36, h.ViewModel.Song.Channels[0].Instrument.PitchEnvelope.Amount);
    }

    [AvaloniaFact]
    public void Saved_user_presets_appear_under_my_presets()
    {
        string folder = Path.Combine(Path.GetTempPath(), "badbox-test-presets-" + Guid.NewGuid());
        try
        {
            var store = new PresetStore(folder);
            store.EnsureFolder();
            File.WriteAllText(Path.Combine(folder, "Wobble" + PresetStore.FileExtension),
                SongSerializer.InstrumentToJson(BuiltInPresets.Get("Acid Bass")!));
            File.WriteAllText(Path.Combine(folder, "Broken" + PresetStore.FileExtension), "{ not json");
            var vm = new MainViewModel(new AudioEngine(new CapturingOutput()), ((App)Application.Current!).Themes, null, store);

            var mine = vm.PresetGroups.Single(g => g.Key == "My presets").ToList();

            Assert.Equal(["Wobble"], mine.Select(p => p.Name));
            Assert.Equal(FilterMode.LowPass, mine[0].Instrument.Filter.Mode);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [AvaloniaFact]
    public void Instrument_changes_while_playing_reach_the_audio()
    {
        var h = new Harness();
        foreach (var row in h.ViewModel.Channels.Skip(1))
            row.Muted = true;
        h.ViewModel.TogglePlayCommand.Execute(null);
        float before = h.Output.PullPeak(44100);

        h.ViewModel.Editor!.Volume.SetValue(0);
        h.Output.PullPeak(4096); // volume glides down over a few ms
        float after = h.Output.PullPeak(44100);

        Assert.True(before > 0.05f);
        Assert.True(after < 0.001f);
    }
}
