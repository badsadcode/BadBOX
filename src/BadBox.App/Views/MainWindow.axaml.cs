using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using BadBox.App.ViewModels;

namespace BadBox.App.Views;

public partial class MainWindow : Window
{
    /// <summary>Width of one bar column in the sequence grid (cell 58 + margins 3 + 3). Must match the XAML.</summary>
    public const double BarWidth = 64;

    /// <summary>
    /// Computer keyboard as a piano, tracker style: the bottom letter row is the white keys from C, the row above
    /// it the black keys; the Q row is the next octave up, with the number row as its black keys.
    /// </summary>
    public static readonly IReadOnlyDictionary<Key, int> PianoKeys = new Dictionary<Key, int>
    {
        [Key.Z] = 0, [Key.S] = 1, [Key.X] = 2, [Key.D] = 3, [Key.C] = 4, [Key.V] = 5, [Key.G] = 6,
        [Key.B] = 7, [Key.H] = 8, [Key.N] = 9, [Key.J] = 10, [Key.M] = 11, [Key.OemComma] = 12,
        [Key.Q] = 12, [Key.D2] = 13, [Key.W] = 14, [Key.D3] = 15, [Key.E] = 16, [Key.R] = 17, [Key.D5] = 18,
        [Key.T] = 19, [Key.D6] = 20, [Key.Y] = 21, [Key.D7] = 22, [Key.U] = 23, [Key.I] = 24,
    };

    /// <summary>Shown by the "?" button. Keep in step with <see cref="OnPreviewKeyDown"/>.</summary>
    private static readonly (string Keys, string Action)[] Shortcuts =
    [
        ("Space", "Play / stop"),
        ("Ctrl+Z, Ctrl+Y", "Undo, redo"),
        ("Ctrl+N", "New song (undo brings the old one back)"),
        ("Ctrl+S, Ctrl+Shift+S", "Save, save as"),
        ("Ctrl+O, Ctrl+E", "Open, export"),
        ("Z S X D C … / Q 2 W 3 E …", "Play notes (two octaves)"),
        ("Page Up / Down", "Keyboard octave"),
        ("Ctrl+R", "Record on/off (records while playing)"),
        ("Ctrl+H", "Hum to notes"),
        ("Click / Shift+click", "Select a note / add to selection"),
        ("Shift+drag", "Box-select notes"),
        ("Drag a note / its end", "Move / resize"),
        ("Ctrl+drag a note", "Copy it"),
        ("Right-click (drag)", "Delete notes"),
        ("↑ ↓ (Shift: octave)", "Transpose selection"),
        ("← →", "Move selection by the grid"),
        ("Ctrl+A, Ctrl+C, Ctrl+X, Ctrl+V", "Select all, copy, cut, paste"),
        ("Ctrl+D", "Duplicate selection after itself"),
        ("Delete", "Delete selection"),
        ("Esc", "Clear selection"),
        ("Ctrl+wheel on the roll", "Taller / shorter rows"),
        ("Knobs: drag up/down", "Turn (sliders: drag sideways)"),
        ("Shift+drag, wheel, arrow keys", "Fine adjustment of knobs and sliders"),
        ("Double-click a knob or slider", "Back to its default"),
        ("Click a knob's or slider's value", "Type an exact value"),
        ("BPM / beats: drag, wheel, double-click", "Change tempo and beats per bar"),
        ("Sequence: Shift+click", "Select boxes to copy, paste, clear"),
    ];

    private int? _loopAnchor;
    private bool _shiftDown;
    private bool _closeConfirmed; // set once the user has answered the "save changes?" question

    public MainWindow()
    {
        InitializeComponent();

        Roll.PitchAuditioned += pitch => ViewModel?.Audition(pitch);
        Roll.Activated += () => { if (ViewModel is { } vm) vm.ActiveArea = MainViewModel.Area.Roll; };
        WaveEditor.WaveDrawn += wave => ViewModel?.Editor?.SetCustomWave(wave);

        // The presets menu is rebuilt each time it opens, so newly saved user presets show up.
        var presetMenu = new MenuFlyout();
        presetMenu.Opening += (_, _) => FillPresetMenu(presetMenu);
        PresetButton.Flyout = presetMenu;
        RecentMenu.SubmenuOpened += (_, _) => FillRecentMenu();
        WireTitleBar();
        WireMenus();
        MidiDeviceBox.DropDownOpened += (_, _) => ViewModel?.RefreshMidiDevices(); // keyboards get plugged in later

        // Loop selection: press on a bar number, drag, release.
        BarStrip.PointerPressed += OnBarStripPressed;
        BarStrip.PointerMoved += OnBarStripMoved;
        BarStrip.PointerReleased += OnBarStripReleased;
        BarStrip.DoubleTapped += (_, _) => ViewModel?.LoopWholeSongCommand.Execute(null);

        // Keys are handled on the way *down* to the focused control (tunnel), so shortcuts work whatever has
        // focus (a focused button would otherwise take Space as a click), except while typing in a text box.
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnPreviewKeyUp, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => ViewModel?.ReleaseAllKeys(); // no stuck notes when switching windows
        Closing += OnClosing;

        // Start with the middle of the keyboard in view rather than the top octave.
        Opened += (_, _) => RollScroller.Offset = new Vector(0, Roll.RowTop(84));
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    /// <summary>
    /// With unsaved changes, closing is put on hold and the user is asked Save / Don't save / Cancel.
    /// The question is async, so the close is cancelled first and repeated once the answer allows it.
    /// </summary>
    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closeConfirmed || ViewModel is not { HasUnsavedChanges: true } vm)
            return;
        e.Cancel = true;
        if (await vm.ConfirmDiscardChangesAsync())
        {
            _closeConfirmed = true;
            Close();
        }
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        _shiftDown = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (e.Source is TextBox || ViewModel is not { } vm)
            return;
        // A focused slider, knob or song display field uses the arrow keys itself (fine adjustment).
        if (e.Source is Controls.ValueControl or Controls.LcdField && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
            return;

        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool plain = e.KeyModifiers == KeyModifiers.None;
        bool handled = true;

        switch (e.Key)
        {
            case Key.Space when plain: vm.TogglePlayCommand.Execute(null); break;
            case Key.A when ctrl: vm.SelectAll(); break;
            case Key.C when ctrl: vm.Copy(); break;
            case Key.X when ctrl: vm.Cut(); break;
            case Key.V when ctrl: vm.Paste(); break;
            case Key.D when ctrl: vm.Duplicate(); break;
            case Key.Delete or Key.Back when !ctrl: vm.DeleteSelection(); break;
            case Key.Escape: vm.Escape(); break;
            case Key.Up when !ctrl: vm.Arrow(0, -1, shift); break;
            case Key.Down when !ctrl: vm.Arrow(0, 1, shift); break;
            case Key.Left when !ctrl: vm.Arrow(-1, 0, shift); break;
            case Key.Right when !ctrl: vm.Arrow(1, 0, shift); break;
            case Key.PageUp: vm.OctaveUpCommand.Execute(null); break;
            case Key.PageDown: vm.OctaveDownCommand.Execute(null); break;
            default:
                if (plain && PianoKeys.TryGetValue(e.Key, out int semitone))
                    vm.KeyboardNoteDown((int)e.Key, semitone);
                else
                    handled = false; // leave everything else (Ctrl+Z, Tab…) to the normal handlers
                break;
        }
        e.Handled = handled;
    }

    private void OnPreviewKeyUp(object? sender, KeyEventArgs e)
    {
        _shiftDown = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (PianoKeys.ContainsKey(e.Key))
            ViewModel?.KeyboardNoteUp((int)e.Key); // even in a text box: never leave a note stuck
    }

    private void OnCellClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: SequenceCellViewModel cell } && ViewModel is { } vm)
            vm.ClickCell(cell, _shiftDown);
    }

    private void OnCellWheel(object? sender, PointerWheelEventArgs e)
    {
        if (sender is Control { DataContext: SequenceCellViewModel cell } && ViewModel is { } vm)
        {
            vm.ChangePattern(cell, e.Delta.Y > 0 ? +1 : -1);
            e.Handled = true;
        }
    }

    /// <summary>Our own title bar: drag to move, double-click to maximise, and the three window buttons.</summary>
    private void WireTitleBar()
    {
        // Lets Windows treat the empty title bar as a real one (snap, double-click, Aero shake). Where the platform
        // doesn't, the handlers below do the same by hand.
        Avalonia.Controls.Chrome.WindowDecorationProperties.SetElementRole(TitleDragArea, WindowDecorationsElementRole.TitleBar);
        TitleDragArea.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.ClickCount == 1)
                BeginMoveDrag(e);
        };
        TitleDragArea.DoubleTapped += (_, _) => ToggleMaximized();
        MinimizeButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaximizeButton.Click += (_, _) => ToggleMaximized();
        CloseWindowButton.Click += (_, _) => Close();
    }

    private void ToggleMaximized() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // The shortcut hints next to the master knob only fit on wider windows.
        if (change.Property == ClientSizeProperty && ShortcutHints is { } hints && RollHint is { } rollHint)
        {
            hints.IsVisible = ClientSize.Width >= 1420;
            rollHint.IsVisible = ClientSize.Width >= 1500;
        }
        // Maximised, the chassis frame and its rounded corners would be cut off by the screen edge.
        if (change.Property == WindowStateProperty && Chassis is { } chassis)
        {
            bool full = WindowState is WindowState.Maximized or WindowState.FullScreen;
            chassis.Margin = new Thickness(full ? 0 : 4);
            chassis.CornerRadius = new CornerRadius(full ? 0 : 10);
        }
    }

    private void WireMenus()
    {
        ExitMenuItem.Click += (_, _) => Close();
        CutMenuItem.Click += (_, _) => ViewModel?.Cut();
        CopyMenuItem.Click += (_, _) => ViewModel?.Copy();
        PasteMenuItem.Click += (_, _) => ViewModel?.Paste();
        DuplicateMenuItem.Click += (_, _) => ViewModel?.Duplicate();
        DeleteMenuItem.Click += (_, _) => ViewModel?.DeleteSelection();
        SelectAllMenuItem.Click += (_, _) => ViewModel?.SelectAll();
        ShortcutsMenuItem.Click += (_, _) => ShowShortcuts();
        MoreShortcutsButton.Click += (_, _) => ShowShortcuts();
        AboutMenuItem.Click += async (_, _) =>
            await new QuestionDialog("BadBox", "A chiptune music tool by Bad Ideas Works.\n\nChips, patterns & noise.",
                "Nice", null).ShowDialog<bool?>(this);

        // Theme menu and theme button: one entry per theme, the current one ticked.
        ThemeMenu.SubmenuOpened += (_, _) => FillThemeItems(ThemeMenu.Items);
        var themeFlyout = new MenuFlyout();
        themeFlyout.Opening += (_, _) => FillThemeItems(themeFlyout.Items);
        ThemeButton.Flyout = themeFlyout;
    }

    private void FillThemeItems(ItemCollection items)
    {
        items.Clear();
        if (ViewModel is not { } vm)
            return;
        foreach (var theme in vm.Themes)
        {
            var item = new MenuItem
            {
                Header = theme.Name,
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = theme == vm.SelectedTheme,
            };
            item.Click += (_, _) => vm.SelectedTheme = theme;
            items.Add(item);
        }
    }

    private void ShowShortcuts() => new ShortcutsWindow(Shortcuts).ShowDialog(this);

    private void FillRecentMenu()
    {
        var items = RecentMenu.Items;
        items.Clear();
        if (ViewModel is not { } vm)
            return;
        var paths = vm.RecentFilePaths;
        if (paths.Count == 0)
        {
            items.Add(new MenuItem { Header = "No recent songs yet", IsEnabled = false });
            return;
        }
        foreach (var path in paths)
        {
            var item = new MenuItem { Header = System.IO.Path.GetFileNameWithoutExtension(path) };
            ToolTip.SetTip(item, path);
            item.Click += async (_, _) => await vm.OpenRecentAsync(path);
            items.Add(item);
        }
        items.Add(new Separator());
        items.Add(new MenuItem { Header = "Clear this list", Command = vm.ClearRecentFilesCommand });
    }

    private void FillPresetMenu(MenuFlyout menu)
    {
        menu.Items.Clear();
        if (ViewModel is not { } vm)
            return;
        foreach (var group in vm.PresetGroups)
        {
            var category = new MenuItem { Header = group.Key, Icon = new Controls.Icon { Kind = "presets" } };
            foreach (var preset in group)
            {
                var item = new MenuItem { Header = preset.Name };
                item.Click += (_, _) => vm.ApplyPreset(preset);
                category.Items.Add(item);
            }
            menu.Items.Add(category);
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "Save this instrument as a preset…", Command = vm.SavePresetCommand,
            Icon = new Controls.Icon { Kind = "save" } });
        menu.Items.Add(new MenuItem { Header = "Load instrument from file…", Command = vm.LoadPresetFileCommand,
            Icon = new Controls.Icon { Kind = "open" } });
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
