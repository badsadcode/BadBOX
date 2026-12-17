using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using BadBox.App.Controls;
using BadBox.App.ViewModels;

namespace BadBox.App.Views;

public partial class MainWindow : Window
{
    /// <summary>Width of one bar column in the sequence grid (cell 50 + margins 3 + 3). Must match the XAML.</summary>
    public const double BarWidth = 56;

    private int? _loopAnchor;

    public MainWindow()
    {
        InitializeComponent();

        // The piano roll reports edits; the view model owns the song and applies them.
        Roll.NoteAdded += note => ViewModel?.AddNote(note);
        Roll.NoteRemoved += note => ViewModel?.RemoveNote(note);
        Roll.NoteResized += (oldNote, newNote) => ViewModel?.ResizeNote(oldNote, newNote);
        Roll.PitchAuditioned += pitch => ViewModel?.Audition(pitch);
        WaveEditor.WaveDrawn += wave => ViewModel?.Editor?.SetCustomWave(wave);

        // The presets menu is rebuilt each time it opens, so newly saved user presets show up.
        var presetMenu = new MenuFlyout();
        presetMenu.Opening += (_, _) => FillPresetMenu(presetMenu);
        PresetButton.Flyout = presetMenu;

        // Loop selection: press on a bar number, drag, release.
        BarStrip.PointerPressed += OnBarStripPressed;
        BarStrip.PointerMoved += OnBarStripMoved;
        BarStrip.PointerReleased += OnBarStripReleased;
        BarStrip.DoubleTapped += (_, _) => ViewModel?.LoopWholeSongCommand.Execute(null);

        // Space = play/stop. Handled on the way *down* to the focused control (tunnel), so it works even when a
        // button has focus (which would otherwise treat Space as a click), but not while typing in a text box.
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);

        // Start with the middle of the keyboard in view rather than the top octave.
        Opened += (_, _) => RollScroller.Offset = new Vector(0, PianoRoll.RowTop(84));
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || e.KeyModifiers != KeyModifiers.None || e.Source is TextBox || ViewModel is not { } vm)
            return;
        vm.TogglePlayCommand.Execute(null);
        e.Handled = true;
    }

    private void OnCellWheel(object? sender, PointerWheelEventArgs e)
    {
        if (sender is Control { DataContext: SequenceCellViewModel cell } && ViewModel is { } vm)
        {
            vm.ChangePattern(cell, e.Delta.Y > 0 ? +1 : -1);
            e.Handled = true;
        }
    }

    private void FillPresetMenu(MenuFlyout menu)
    {
        menu.Items.Clear();
        if (ViewModel is not { } vm)
            return;
        foreach (var group in vm.PresetGroups)
        {
            var category = new MenuItem { Header = group.Key };
            foreach (var preset in group)
            {
                var item = new MenuItem { Header = preset.Name };
                item.Click += (_, _) => vm.ApplyPreset(preset);
                category.Items.Add(item);
            }
            menu.Items.Add(category);
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "Save this instrument as a preset…", Command = vm.SavePresetCommand });
        menu.Items.Add(new MenuItem { Header = "Load instrument from file…", Command = vm.LoadPresetFileCommand });
    }

    private int BarAt(PointerEventArgs e) =>
        Math.Clamp((int)(e.GetPosition(BarStrip).X / BarWidth), 0, Math.Max(0, (ViewModel?.Song.BarCount ?? 1) - 1));

    private void OnBarStripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ViewModel is not { } vm || !e.GetCurrentPoint(BarStrip).Properties.IsLeftButtonPressed)
            return;
        _loopAnchor = BarAt(e);
        vm.PreviewLoop(_loopAnchor.Value, _loopAnchor.Value);
        e.Pointer.Capture(BarStrip);
        e.Handled = true;
    }

    private void OnBarStripMoved(object? sender, PointerEventArgs e)
    {
        if (_loopAnchor is { } anchor)
            ViewModel?.PreviewLoop(anchor, BarAt(e));
    }

    private void OnBarStripReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_loopAnchor is not { } anchor)
            return;
        _loopAnchor = null;
        e.Pointer.Capture(null);
        ViewModel?.SetLoop(anchor, BarAt(e));
    }
}
