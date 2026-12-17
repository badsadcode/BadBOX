using System.Collections.Immutable;
using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Threading;
using BadBox.App.Services;
using BadBox.Audio;
using BadBox.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BadBox.App.ViewModels;

/// <summary>A choice in the grid-snap picker.</summary>
public sealed record GridOption(string Name, int PerBeat)
{
    public override string ToString() => Name;
}

/// <summary>
/// Owns the song, the undo history and the audio engine; everything the main window shows.
/// </summary>
/// <remarks>
/// Rules that keep this manageable:
/// 1. Every edit goes through <see cref="History"/>, and its undo/redo actions refer to model objects
///    (Channel, Pattern, bar index), never to row/cell view models, because those get rebuilt.
/// 2. After any history change the audio engine gets a fresh snapshot (<see cref="OnHistoryChanged"/>).
/// 3. Edits that change the song's shape (channels, bars, loop) use <see cref="EditStructure"/>, which records
///    the whole shape before and after and rebuilds the grid.
/// </remarks>
public sealed partial class MainViewModel : ViewModelBase, IChannelHost, IRollHost, IHumHost, IDisposable
{
    private static readonly TimeSpan QuickMerge = TimeSpan.FromSeconds(1.5);

    private readonly AudioEngine _engine;
    private readonly ThemeManager _themes;
    private readonly IFileDialogs? _dialogs;
    private readonly PresetStore _presets;
    private readonly DispatcherTimer _playheadTimer;
    private int _playingBar = -1;

    /// <param name="autosave">Crash protection; null (tests) = no autosave.</param>
    /// <param name="recent">Recent files list; null (tests) = not remembered.</param>
    /// <param name="midi">MIDI keyboard input; null = none.</param>
    public MainViewModel(AudioEngine engine, ThemeManager themes, IFileDialogs? dialogs, PresetStore? presets = null,
        AutosaveStore? autosave = null, RecentFiles? recent = null, BadBox.Midi.IMidiKeyboard? midi = null,
        BadBox.Audio.Transcription.IMicrophone? microphone = null)
    {
        _midi = midi;
        _microphone = microphone;
        if (midi is not null)
        {
            midi.NoteOn += OnMidiNoteOn;
            midi.NoteOff += OnMidiNoteOff;
        }
        _engine = engine;
        _themes = themes;
        _dialogs = dialogs;
        _presets = presets ?? PresetStore.Default;
        _autosave = autosave;
        _recent = recent;
        if (autosave is not null)
        {
            _autosaveTimer = new DispatcherTimer(AutosaveInterval, DispatcherPriority.Background, (_, _) => AutosaveNow());
            _autosaveTimer.Start();
        }
        _themes.Changed += OnThemeChanged;
        SelectedTheme = themes.Current;
        _playheadTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Render, (_, _) => UpdatePlayhead());
        History.Changed += OnHistoryChanged;
        Roll = new PianoRollViewModel(this);

        StatusText = engine.HasDevice
            ? "Click a box to edit that bar. Click the grid to add notes. Drag across bar numbers to set the loop."
            : $"No sound: {engine.OutputName}. You can still edit, save and export WAV.";
        LoadSong(DemoSong.Create());
    }

    public Song Song { get; private set; } = null!;

    /// <summary>The piano roll: view, selection and note editing.</summary>
    public PianoRollViewModel Roll { get; }
    public UndoHistory History { get; } = new();
    public ObservableCollection<ChannelRowViewModel> Channels { get; } = [];
    public ObservableCollection<BarHeaderViewModel> Bars { get; } = [];
    public IReadOnlyList<ThemeInfo> Themes => _themes.All;
    public string AudioOutputName => _engine.OutputName;
    public bool HasAudioDevice => _engine.HasDevice;

    public IReadOnlyList<GridOption> GridOptions { get; } =
    [
        new("1/4", 1), new("1/8", 2), new("1/8 triplet", 3), new("1/16", 4),
        new("1/16 triplet", 6), new("1/32", 8), new("1/32 triplet", 12), new("1/64", 16),
    ];

    [ObservableProperty] public partial ThemeInfo SelectedTheme { get; set; }
    [ObservableProperty] public partial bool IsPlaying { get; private set; }
    [ObservableProperty] public partial string StatusText { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionTitle), nameof(SelectedChannelBrush), nameof(PatternLabel), nameof(PatternNumberText), nameof(PatternShareText), nameof(RollTitle))]
    public partial SequenceCellViewModel? SelectedCell { get; private set; }

    /// <summary>Instrument and mixer panel for the selected channel.</summary>
    [ObservableProperty] public partial ChannelEditorViewModel? Editor { get; private set; }

    /// <summary>Notes of the pattern under the selected cell; what the piano roll shows.</summary>
    [ObservableProperty] public partial ImmutableArray<Note> SelectedNotes { get; private set; } = ImmutableArray<Note>.Empty;

    public int TicksPerBar => Song.TicksPerBar;
    public int TicksPerBeat => Song.TicksPerBeat;
    public int GridTicks => Song.GridTicks;

    /// <summary>Piano roll header, e.g. "LEAD / PATTERN 02".</summary>
    public string RollTitle => SelectedCell is { } cell
        ? $"{cell.Row.Name.ToUpperInvariant()} / {(cell.PatternNumber > 0 ? $"PATTERN {cell.PatternNumber:00}" : "EMPTY BAR")}"
        : "";

    public string SelectionTitle => SelectedCell is { } cell ? $"{cell.Row.Name} · bar {cell.Bar + 1}" : "";
    public string PatternLabel => SelectedCell is { PatternNumber: > 0 } cell ? $"Pattern {cell.PatternNumber}" : "Empty";

    /// <summary>The selected pattern number for the piano roll header ("02"), or "--" for an empty bar.</summary>
    public string PatternNumberText => SelectedCell is { PatternNumber: > 0 } cell ? cell.PatternNumber.ToString("00") : "--";

    /// <summary>Which bars play the selected cell's pattern, e.g. "PATTERN 2 IS SHARED BY BARS 2 &amp; 6".</summary>
    public string PatternShareText
    {
        get
        {
            if (SelectedCell is not { PatternNumber: > 0 } cell)
                return "";
            var sequence = cell.Row.Channel.Sequence;
            var bars = Enumerable.Range(0, Song.BarCount).Where(b => b < sequence.Length && sequence[b] == cell.PatternNumber)
                .Select(b => (b + 1).ToString()).ToList();
            return bars.Count <= 1
                ? $"PATTERN {cell.PatternNumber} IS ONLY IN BAR {cell.Bar + 1}"
                : $"PATTERN {cell.PatternNumber} IS SHARED BY BARS {string.Join(", ", bars[..^1])} & {bars[^1]}";
        }
    }
    public IBrush SelectedChannelBrush => SelectedCell?.Row.Brush ?? Brushes.Transparent;
    public bool CanAddChannel => Song.Channels.Count < Song.MaxChannels;

    // ---- Presets -------------------------------------------------------------------------------

    /// <summary>Presets grouped for the menu: built-in categories first, then the user's own (read fresh from disk).</summary>
    public IReadOnlyList<IGrouping<string, Preset>> PresetGroups =>
        [.. BuiltInPresets.All.Concat(_presets.List()).GroupBy(p => p.Category)];

    public void ApplyPreset(Preset preset)
    {
        if (Editor is null)
            return;
        Editor.ApplyPreset(preset.Instrument.Clone(), preset.Name);
        // Let the user hear what they picked: middle C, or C3 for drums, which are tuned lower.
        if (SelectedCell is { } cell)
            Preview(cell.Row.Channel, new Note(preset.Category == "Drums" ? 48 : 60, 0, Song.TicksPerBeat));
        StatusText = $"Loaded preset \"{preset.Name}\" on {Editor.Channel.Name}.";
    }

    [RelayCommand]
    private async Task SavePreset()
    {
        if (_dialogs is null || Editor is null)
            return;
        _presets.EnsureFolder();
        if (await _dialogs.OpenWriteAsync(FileKind.Instrument, Editor.Channel.Name + PresetStore.FileExtension, _presets.Folder) is not { } stream)
            return;
        try
        {
            await using (stream)
            await using (var writer = new StreamWriter(stream))
                await writer.WriteAsync(SongSerializer.InstrumentToJson(Editor.Channel.Instrument));
            StatusText = "Preset saved. Presets saved in the presets folder appear under \"My presets\".";
        }
        catch (Exception ex)
        {
            StatusText = $"Could not save the preset: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task LoadPresetFile()
    {
        if (_dialogs is null || Editor is null || await _dialogs.OpenReadAsync(FileKind.Instrument, _presets.Folder) is not { } stream)
            return;
        try
        {
            string json;
            await using (stream)
            using (var reader = new StreamReader(stream))
                json = await reader.ReadToEndAsync();
            ApplyPreset(new Preset("from file", "File", SongSerializer.InstrumentFromJson(json)));
        }
        catch (Exception ex)
        {
            StatusText = $"Could not load that instrument: {ex.Message}";
        }
    }

    // ---- Song settings ----------------------------------------------------------------------

    public string SongName
    {
        get => Song.Name;
        set
        {
            if (value == Song.Name)
                return;
            Song.Name = value;
            OnPropertyChanged();
            MarkChangedOutsideHistory();
        }
    }

    public decimal? Tempo
    {
        get => (decimal)Song.Tempo;
        set
        {
            double from = Song.Tempo;
            double to = Math.Clamp((double)(value ?? 120), 20, 999);
            if (to == from)
                return;
            SetTempo(to);
            History.Push("Change tempo", () => SetTempo(from), () => SetTempo(to), "tempo", QuickMerge);
        }
    }

    private void SetTempo(double bpm)
    {
        Song.Tempo = bpm;
        OnPropertyChanged(nameof(Tempo));
        OnPropertyChanged(nameof(Bpm));
    }

    /// <summary><see cref="Tempo"/> as a plain number, for the song display.</summary>
    public double Bpm
    {
        get => Song.Tempo;
        set => Tempo = (decimal)value;
    }

    /// <summary><see cref="BeatsPerBar"/> as a plain number, for the song display.</summary>
    public double Beats
    {
        get => Song.BeatsPerBar;
        set => BeatsPerBar = (decimal)value;
    }

    public double MasterVolume
    {
        get => Song.MasterVolume;
        set
        {
            double from = Song.MasterVolume;
            if (value == from)
                return;
            SetMasterVolume(value);
            History.Push("Change master volume", () => SetMasterVolume(from), () => SetMasterVolume(value), "master", QuickMerge);
        }
    }

    private void SetMasterVolume(double volume)
    {
        Song.MasterVolume = volume;
        OnPropertyChanged(nameof(MasterVolume));
    }

    public decimal? BarCount
    {
        get => Song.BarCount;
        set
        {
            int bars = Math.Clamp((int)(value ?? Song.BarCount), 1, Song.MaxBars);
            if (bars == Song.BarCount)
                return;
            EditStructure("Change song length", () =>
            {
                // A loop that covered the whole song keeps covering it.
                if (Song.LoopStart == 0 && Song.LoopLength == Song.BarCount)
                    Song.LoopLength = bars;
                Song.BarCount = bars;
            }, mergeKey: "bars");
        }
    }

    public decimal? BeatsPerBar
    {
        get => Song.BeatsPerBar;
        set
        {
            int beats = Math.Clamp((int)(value ?? Song.BeatsPerBar), 1, 16);
            if (beats != Song.BeatsPerBar)
                EditStructure("Change beats per bar", () => Song.BeatsPerBar = beats, mergeKey: "beats");
        }
    }

    /// <summary>Snap resolution. An editing preference saved with the song, but not an undoable edit.</summary>
    public GridOption SelectedGrid
    {
        get => GridOptions.FirstOrDefault(g => g.PerBeat == Song.GridPerBeat) ?? GridOptions[3];
        set
        {
            if (value is null || value.PerBeat == Song.GridPerBeat)
                return;
            Song.GridPerBeat = value.PerBeat;
            MarkChangedOutsideHistory(); // saved with the song
            OnPropertyChanged();
            OnPropertyChanged(nameof(GridTicks));
            Roll.Refresh();
        }
    }

    // ---- Loop ---------------------------------------------------------------------------------

    public string LoopLabel => Song.LoopStart == 0 && Song.LoopLength == Song.BarCount
        ? "Loop: whole song"
        : $"Loop: bars {Song.LoopStart + 1}–{Song.LoopEnd}";

    /// <summary>Sets the loop to the bars from <paramref name="firstBar"/> to <paramref name="lastBar"/> (inclusive, any order).</summary>
    public void SetLoop(int firstBar, int lastBar)
    {
        int start = Math.Clamp(Math.Min(firstBar, lastBar), 0, Song.BarCount - 1);
        int end = Math.Clamp(Math.Max(firstBar, lastBar), 0, Song.BarCount - 1);
        if (start == Song.LoopStart && end - start + 1 == Song.LoopLength)
        {
            RefreshLoop(); // clears a drag preview that ended where it started
            return;
        }
        EditStructure("Set loop", () =>
        {
            Song.LoopStart = start;
            Song.LoopLength = end - start + 1;
        });
    }

    [RelayCommand]
    private void LoopWholeSong() => SetLoop(0, Song.BarCount - 1);

    /// <summary>Shows a loop selection that is still being dragged, without recording anything yet.</summary>
    public void PreviewLoop(int firstBar, int lastBar)
    {
        int start = Math.Min(firstBar, lastBar), end = Math.Max(firstBar, lastBar);
        foreach (var header in Bars)
            header.IsInLoop = header.Bar >= start && header.Bar <= end;
    }

    private void RefreshLoop()
    {
        foreach (var header in Bars)
            header.IsInLoop = header.Bar >= Song.LoopStart && header.Bar < Song.LoopEnd;
        OnPropertyChanged(nameof(LoopLabel));
        if (!IsPlaying)
            ShowStartPosition();
    }

    // ---- Channels -----------------------------------------------------------------------------

    [RelayCommand]
    private void AddChannel()
    {
        if (!CanAddChannel)
            return;
        var channel = new Channel { Name = $"Channel {Song.Channels.Count + 1}", Sequence = new int[Song.BarCount] };
        EditStructure("Add channel", () => Song.Channels.Add(channel));
        FocusChannel(channel);
    }

    public void DuplicateChannel(ChannelRowViewModel row)
    {
        if (!CanAddChannel)
            return;
        var copy = row.Channel.Clone();
        copy.Name = row.Channel.Name + " copy";
        copy.Solo = false;
        EditStructure("Duplicate channel", () => Song.Channels.Insert(row.Index + 1, copy));
        FocusChannel(copy);
    }

    public void DeleteChannel(ChannelRowViewModel row)
    {
        if (Song.Channels.Count <= 1)
        {
            StatusText = "A song needs at least one channel.";
            return;
        }
        EditStructure("Delete channel", () => Song.Channels.Remove(row.Channel));
    }

    public void ChannelSettingsChanged(ChannelRowViewModel row)
    {
        MarkChangedOutsideHistory();
        if (SelectedCell?.Row == row)
        {
            OnPropertyChanged(nameof(SelectionTitle));
            OnPropertyChanged(nameof(RollTitle));
            if (Editor?.Channel == row.Channel)
                Editor.RefreshTitle();
        }
        SyncAudio();
    }

    // ---- Structural edits ---------------------------------------------------------------------

    /// <summary>Everything about the song's shape that structural edits can change.</summary>
    private sealed record Structure(int Bars, int Beats, int LoopStart, int LoopLength, Channel[] Channels, int[][] Sequences);

    private Structure CaptureStructure() => new(Song.BarCount, Song.BeatsPerBar, Song.LoopStart, Song.LoopLength,
        [.. Song.Channels], [.. Song.Channels.Select(c => (int[])c.Sequence.Clone())]);

    private void RestoreStructure(Structure s)
    {
        Song.BarCount = s.Bars;
        Song.BeatsPerBar = s.Beats;
        Song.LoopStart = s.LoopStart;
        Song.LoopLength = s.LoopLength;
        Song.Channels.Clear();
        Song.Channels.AddRange(s.Channels);
        for (int i = 0; i < s.Channels.Length; i++)
            s.Channels[i].Sequence = (int[])s.Sequences[i].Clone();
        RebuildGrid();
    }

    /// <summary>
    /// Runs an edit that changes the song's shape and records it as one undo step: the shape is captured
    /// before and after, and undo/redo restore those captures. Simple and hard to get wrong.
    /// </summary>
    private void EditStructure(string name, Action change, string? mergeKey = null)
    {
        var before = CaptureStructure();
        change();
        Song.Normalize();
        var after = CaptureStructure();
        RebuildGrid();
        History.Push(name, () => RestoreStructure(before), () => RestoreStructure(after), mergeKey, QuickMerge);
    }

    /// <summary>Recreates rows, cells and bar headers from the song, keeping the selection where possible.</summary>
    private void RebuildGrid()
    {
        var selectedChannel = SelectedCell?.Row.Channel;
        int selectedBar = SelectedCell?.Bar ?? 0;

        Channels.Clear();
        for (int i = 0; i < Song.Channels.Count; i++)
            Channels.Add(new ChannelRowViewModel(Song.Channels[i], i, Song.BarCount, _themes, this));
        Bars.Clear();
        for (int bar = 0; bar < Song.BarCount; bar++)
            Bars.Add(new BarHeaderViewModel(bar));
        _playingBar = -1;
        _rangeAnchor = null;
        RefreshLoop();

        OnPropertyChanged(nameof(BarCount));
        OnPropertyChanged(nameof(BeatsPerBar));
        OnPropertyChanged(nameof(Beats));
        OnPropertyChanged(nameof(TicksPerBar));
        OnPropertyChanged(nameof(CanAddChannel));
        AddChannelCommand.NotifyCanExecuteChanged();

        SelectedCell = null;
        var row = Channels.FirstOrDefault(r => r.Channel == selectedChannel) ?? Channels.FirstOrDefault();
        if (row is not null)
            SelectCell(row.Cells[Math.Min(selectedBar, row.Cells.Count - 1)]);
    }

    // ---- Selection ----------------------------------------------------------------------------

    public void SelectCell(SequenceCellViewModel cell)
    {
        if (SelectedCell is not null)
            SelectedCell.IsSelected = false;
        cell.IsSelected = true;
        foreach (var row in Channels)
            row.IsSelected = row == cell.Row;
        foreach (var header in Bars)
            header.IsSelected = header.Bar == cell.Bar;
        bool channelChanged = SelectedCell?.Row.Channel != cell.Row.Channel;
        SelectedCell = cell;
        if (Editor is null)
            Editor = new ChannelEditorViewModel(cell.Row.Channel, History, FocusChannel);
        else
            Editor.ShowChannel(cell.Row.Channel);
        if (channelChanged)
            Roll.ClearSelection();
        Roll.EnsureBarVisible(cell.Bar);
        RefreshSelectedNotes();
    }

    private SequenceCellViewModel? CellFor(Channel channel, int bar) =>
        Channels.FirstOrDefault(r => r.Channel == channel) is { } row && bar >= 0 && bar < row.Cells.Count ? row.Cells[bar] : null;

    /// <summary>Makes sure a channel is selected (keeping the bar) and its panel shows current values. Used by undo.</summary>
    private void FocusChannel(Channel channel)
    {
        if (SelectedCell?.Row.Channel != channel && CellFor(channel, SelectedCell?.Bar ?? 0) is { } cell)
            SelectCell(cell);
        Editor?.Refresh();
    }

    /// <summary>Brings an edited bar into view and refreshes everything shown for it. Used by undo.</summary>
    private void ShowEdit(Channel channel, int bar)
    {
        if (CellFor(channel, bar) is not { } cell)
            return;
        // Note edits can create patterns in several bars; refresh the whole row.
        foreach (var other in cell.Row.Cells)
            other.RefreshAppearance();
        if (cell.Row.Channel != SelectedCell?.Row.Channel || cell.Bar < Roll.FirstBar || cell.Bar >= Roll.FirstBar + Roll.ShownBars)
        {
            SelectCell(cell);
            return;
        }
        Roll.Refresh();
        RefreshSelectedNotes();
        OnPropertyChanged(nameof(PatternLabel));
        OnPropertyChanged(nameof(PatternNumberText));
        OnPropertyChanged(nameof(PatternShareText));
        OnPropertyChanged(nameof(RollTitle));
    }

    private void RefreshSelectedNotes() =>
        SelectedNotes = SelectedCell is { } cell && cell.Row.Channel.PatternAt(cell.Bar) is { } pattern
            ? pattern.Notes
            : ImmutableArray<Note>.Empty;

    // ---- Pattern numbers ----------------------------------------------------------------------

    /// <summary>Scroll wheel / buttons: step a cell's pattern number. Going past the last pattern creates a new empty one.</summary>
    public void ChangePattern(SequenceCellViewModel cell, int delta)
    {
        var channel = cell.Row.Channel;
        int bar = cell.Bar;
        int from = channel.Sequence[bar];
        int to = Math.Clamp(from + delta, 0, channel.Patterns.Count + 1);
        if (to == from)
            return;
        // A newly created pattern stays in the list on undo: harmless, and it keeps pattern numbers stable.
        if (to > channel.Patterns.Count)
            channel.Patterns.Add(new Pattern());
        SetPatternNumber(channel, bar, to);
        History.Push("Change pattern", () => SetPatternNumber(channel, bar, from), () => SetPatternNumber(channel, bar, to),
            mergeKey: $"pattern {channel.Id}:{bar}", mergeWindow: TimeSpan.FromSeconds(1));
    }

    private void SetPatternNumber(Channel channel, int bar, int number)
    {
        if (bar < channel.Sequence.Length)
            channel.Sequence[bar] = number;
        ShowEdit(channel, bar);
    }

    [RelayCommand] private void NextPattern() { if (SelectedCell is { } c) ChangePattern(c, +1); }
    [RelayCommand] private void PreviousPattern() { if (SelectedCell is { } c) ChangePattern(c, -1); }

    // ---- Note editing -------------------------------------------------------------------------

    /// <summary>Adds a note to the selected bar (the piano roll's mouse gestures go through <see cref="Roll"/> instead).</summary>
    public void AddNote(Note note)
    {
        if (SelectedCell is not { } cell)
            return;
        var channel = cell.Row.Channel;
        int bar = cell.Bar;
        EditChannel(channel, bar, "Add note", () => EnsurePattern(channel, bar).Add(note));
        Preview(channel, note);
    }

    public void RemoveNote(Note note)
    {
        if (SelectedCell is not { } cell || cell.Row.Channel.PatternAt(cell.Bar) is not { } pattern || !pattern.Notes.Contains(note))
            return;
        EditChannel(cell.Row.Channel, cell.Bar, "Delete note", () => pattern.Remove(note));
    }

    /// <summary>Plays a pitch on the selected channel's instrument, e.g. when the keyboard column is clicked.</summary>
    public void Audition(int pitch)
    {
        if (SelectedCell is { } cell)
            Preview(cell.Row.Channel, new Note(pitch, 0, Song.TicksPerBeat / 2));
    }

    private void Preview(Channel channel, Note note)
    {
        // As long as the note, within limits: very short is hard to hear, very long gets annoying.
        double seconds = Math.Clamp(note.Length * Song.SecondsPerTick, 0.12, 0.6);
        _engine.Preview(channel, note.Pitch, seconds, note.Velocity);
    }

    /// <summary>Drawing into an empty bar gives it a brand-new pattern, so you can just start drawing.</summary>
    private static Pattern EnsurePattern(Channel channel, int bar)
    {
        if (channel.PatternAt(bar) is { } existing)
            return existing;
        channel.Patterns.Add(new Pattern());
        channel.Sequence[bar] = channel.Patterns.Count;
        return channel.PatternAt(bar)!;
    }

    // ---- IRollHost: how the piano roll edits the song ---------------------------------------

    Channel? IRollHost.EditedChannel => SelectedCell?.Row.Channel;

    void IRollHost.SelectBar(int bar)
    {
        if (SelectedCell is { } cell && cell.Bar != bar && bar >= 0 && bar < cell.Row.Cells.Count)
            SelectCell(cell.Row.Cells[bar]);
    }

    void IRollHost.PreviewNote(Channel channel, int pitch, int lengthTicks, double velocity) =>
        Preview(channel, new Note(pitch, 0, lengthTicks, velocity));

    /// <summary>A channel's patterns, their notes and its sequence: everything a note edit can change.</summary>
    private sealed record ChannelState(Pattern[] Patterns, ImmutableArray<Note>[] Notes, int[] Sequence);

    private static ChannelState Capture(Channel channel) =>
        new([.. channel.Patterns], [.. channel.Patterns.Select(p => p.Notes)], (int[])channel.Sequence.Clone());

    private static void Restore(Channel channel, ChannelState state)
    {
        channel.Patterns.Clear();
        channel.Patterns.AddRange(state.Patterns);
        for (int i = 0; i < state.Patterns.Length; i++)
            state.Patterns[i].Notes = state.Notes[i];
        channel.Sequence = (int[])state.Sequence.Clone();
    }

    /// <summary>
    /// Runs a note edit and records it for undo by capturing the channel before and after. Cheap, because
    /// note lists are immutable and are shared, not copied. One mechanism for every kind of note edit
    /// (add, delete, move, resize, paste, velocity…), so undo can't get out of step with what happened.
    /// </summary>
    public void EditChannel(Channel channel, int bar, string name, Action change, string? mergeKey = null, TimeSpan? mergeWindow = null)
    {
        var before = Capture(channel);
        change();
        var after = Capture(channel);
        ShowEdit(channel, bar);
        History.Push(name,
            () => { Restore(channel, before); ShowEdit(channel, bar); },
            () => { Restore(channel, after); ShowEdit(channel, bar); },
            mergeKey, mergeWindow);
    }

    // ---- Key, scale and view ------------------------------------------------------------------

    public static IReadOnlyList<Option<int>> KeyOptions { get; } = [.. Scales.KeyNames.Select((name, i) => new Option<int>(i, name))];
    public static IReadOnlyList<Option<ScaleType>> ScaleOptions { get; } =
        [.. Enum.GetValues<ScaleType>().Select(s => new Option<ScaleType>(s, Scales.Name(s)))];
    public static IReadOnlyList<Option<int>> ViewOptions { get; } =
        [.. PianoRollViewModel.ViewSizes.Select(n => new Option<int>(n, n == 1 ? "1 bar" : $"{n} bars"))];

    public Option<int> SelectedKey
    {
        get => KeyOptions[Song.Key];
        set
        {
            if (value is null || value.Value == Song.Key)
                return;
            int from = Song.Key, to = value.Value;
            SetKeyAndScale(to, Song.Scale);
            var scale = Song.Scale;
            History.Push("Change key", () => SetKeyAndScale(from, scale), () => SetKeyAndScale(to, scale));
        }
    }

    public Option<ScaleType> SelectedScale
    {
        get => ScaleOptions.First(o => o.Value == Song.Scale);
        set
        {
            if (value is null || value.Value == Song.Scale)
                return;
            var from = Song.Scale;
            var to = value.Value;
            int key = Song.Key;
            SetKeyAndScale(key, to);
            History.Push("Change scale", () => SetKeyAndScale(key, from), () => SetKeyAndScale(key, to));
        }
    }

    private void SetKeyAndScale(int key, ScaleType scale)
    {
        Song.Key = key;
        Song.Scale = scale;
        OnPropertyChanged(nameof(SelectedKey));
        OnPropertyChanged(nameof(SelectedScale));
        Roll.Refresh();
    }

    /// <summary>How many bars the piano roll shows. A view setting: not saved, not undoable.</summary>
    public Option<int> SelectedView
    {
        get => ViewOptions.First(o => o.Value == Roll.VisibleBars);
        set
        {
            if (value is null || value.Value == Roll.VisibleBars)
                return;
            Roll.VisibleBars = value.Value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectionTitle));
        }
    }

    // ---- Playing notes: computer keyboard and MIDI keyboard -------------------------------------
    //
    // Every played note goes through NoteDown/NoteUp, whatever it came from. There it's heard, and depending
    // on the mode also written: step input (stopped) writes at the cursor; recording (playing) writes where
    // it was played. Keys are identified by a number so a release finds its note: computer keys use their
    // key code, MIDI keys MidiKeyBase + pitch.

    private const int MidiKeyBase = 100_000;

    private readonly HashSet<int> _heldKeys = [];
    private bool _insertedSinceAdvance;

    /// <summary>Octave of the lower keyboard row (Z = C of this octave); the upper row (Q…) is one higher.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OctaveLabel))]
    public partial int KeyboardOctave { get; set; } = 3;

    public string OctaveLabel => $"C{KeyboardOctave}";

    /// <summary>When on (and stopped), notes played are written at the cursor, which then moves on.</summary>
    [ObservableProperty] public partial bool StepInput { get; set; }

    [RelayCommand] private void OctaveUp() => KeyboardOctave = Math.Min(6, KeyboardOctave + 1);
    [RelayCommand] private void OctaveDown() => KeyboardOctave = Math.Max(1, KeyboardOctave - 1);

    /// <summary>A piano key on the computer keyboard went down. <paramref name="semitone"/> counts from the lower row's C.</summary>
    public void KeyboardNoteDown(int key, int semitone) =>
        NoteDown(key, (KeyboardOctave + 1) * 12 + semitone, velocity: 1);

    public void KeyboardNoteUp(int key) => NoteUp(key);

    /// <summary>A key on the MIDI keyboard went down (on the UI thread). Velocity 1–127.</summary>
    public void MidiNoteDown(int pitch, int velocity) => NoteDown(MidiKeyBase + pitch, pitch, Math.Clamp(velocity / 127.0, 0.05, 1));

    public void MidiNoteUp(int pitch) => NoteUp(MidiKeyBase + pitch);

    private void NoteDown(int key, int pitch, double velocity)
    {
        if (SelectedCell is not { } cell || !_heldKeys.Add(key))
            return; // no channel, or key repeat
        pitch = Math.Clamp(pitch, PianoRollViewModel.LowestPitch, PianoRollViewModel.HighestPitch);
        _engine.HoldNote(key, cell.Row.Channel, pitch, velocity);

        if (IsPlaying && IsRecording)
            StartRecordedNote(key, cell.Row.Channel, pitch, velocity);
        else if (StepInput && !IsPlaying)
        {
            Roll.InsertAtCursor(pitch); // keys held together land together: a chord
            _insertedSinceAdvance = true;
        }
    }

    private void NoteUp(int key)
    {
        if (!_heldKeys.Remove(key))
            return;
        _engine.ReleaseNote(key);
        FinishRecordedNote(key);
        if (_heldKeys.Count == 0 && _insertedSinceAdvance)
        {
            _insertedSinceAdvance = false;
            Roll.AdvanceCursor();
        }
    }

    /// <summary>Lets go of every held key, e.g. when the window loses focus mid-note.</summary>
    public void ReleaseAllKeys()
    {
        foreach (int key in _heldKeys.ToList())
            NoteUp(key);
    }

    // ---- Hum to notes ---------------------------------------------------------------------------

    /// <summary>Opens the Hum to notes window and, if the user says so, inserts what it found.</summary>
    [RelayCommand]
    private async Task HumToNotes()
    {
        if (_dialogs is null || SelectedCell is not { } cell)
            return;
        var hum = new HumViewModel(_dialogs, Song, cell.Row.Name, Roll.CursorSongTick, _microphone, this);
        bool insert = await _dialogs.ShowHumToNotesAsync(hum);
        hum.Abandon(); // in case the window was closed mid-recording
        if (insert && hum.Result is { } result)
        {
            // Humming along with the song: everything was heard (and so sung) a little late; move it back.
            var notes = result.Notes.Select(n => n with { Start = Math.Max(0, n.Start - hum.TimeShiftSeconds) }).ToList();
            InsertHummedNotes(cell.Row.Channel, notes, hum.StartTick, hum.Quantize);
        }
    }

    private readonly BadBox.Audio.Transcription.IMicrophone? _microphone;

    (int StartTick, double CountInSeconds) IHumHost.StartSongForHumming()
    {
        if (IsPlaying)
            TogglePlay();
        int countInBars = CountIn ? 1 : 0;
        _engine.Play(Song, countInBars); // from the loop start, after the count-in
        _playheadTimer.Start();
        IsPlaying = true;
        return (Song.LoopStart * Song.TicksPerBar, countInBars * Song.TicksPerBar * Song.SecondsPerTick);
    }

    void IHumHost.StopSong()
    {
        if (IsPlaying)
            TogglePlay();
    }

    double IHumHost.OutputLatencySeconds => _engine.LatencySeconds;

    /// <summary>
    /// Puts transcribed notes into a channel, starting at a song position: seconds become ticks at the song's
    /// tempo, optionally snapped to the grid. One undo step; the new notes end up selected. Returns how many fit.
    /// </summary>
    public int InsertHummedNotes(Channel channel, IReadOnlyList<BadBox.Audio.Transcription.FoundNote> notes, int startTick, bool quantize)
    {
        int grid = Song.GridTicks;
        var placed = new List<(Pattern, Note, int)>();
        int firstBar = Math.Clamp(startTick / Song.TicksPerBar, 0, Song.BarCount - 1);
        EditChannel(channel, firstBar, "Hum to notes", () =>
        {
            foreach (var found in notes)
            {
                int start = startTick + (int)Math.Round(found.Start / Song.SecondsPerTick);
                int length = (int)Math.Round(found.Duration / Song.SecondsPerTick);
                if (quantize)
                {
                    start = (int)Math.Round((double)start / grid) * grid;
                    length = Math.Max(grid, (int)Math.Round((double)length / grid) * grid);
                }
                if (start >= Song.TotalTicks)
                    break; // past the end of the song
                int bar = start / Song.TicksPerBar;
                var note = new Note(found.Pitch, start - bar * Song.TicksPerBar, Math.Max(1, length), found.Velocity);
                var pattern = EnsurePattern(channel, bar);
                pattern.Add(note);
                placed.Add((pattern, note, bar));
            }
        });
        Roll.Select(placed);
        int skipped = notes.Count - placed.Count;
        StatusText = $"Inserted {placed.Count} hummed notes into {channel.Name}."
            + (skipped > 0 ? $" {skipped} didn't fit before the end of the song (add bars and hum again)." : "")
            + " Undo (Ctrl+Z) removes them all.";
        return placed.Count;
    }

    // ---- Recording -------------------------------------------------------------------------------

    private sealed record HeldNote(Channel Channel, int Pitch, double Velocity, int StartTick);

    private readonly Dictionary<int, HeldNote> _recording = [];
    private int _takeId;

    /// <summary>
    /// Record mode: while the song plays, notes played on the selected channel are written into it.
    /// Everything recorded in one go (one take) is one undo step.
    /// </summary>
    [ObservableProperty] public partial bool IsRecording { get; set; }

    /// <summary>Snap recorded notes to the grid (start and length). Off keeps exactly what was played.</summary>
    [ObservableProperty] public partial bool Quantize { get; set; } = true;

    [RelayCommand] private void ToggleRecord() => IsRecording = !IsRecording;

    /// <summary>Metronome: a click on every beat while playing (never in exports).</summary>
    [ObservableProperty] public partial bool Metronome { get; set; }

    partial void OnMetronomeChanged(bool value) => _engine.Metronome = value;

    /// <summary>One bar of clicks before recording (and humming along) starts, so you can come in on the first note.</summary>
    [ObservableProperty] public partial bool CountIn { get; set; } = true;

    partial void OnIsRecordingChanged(bool value)
    {
        if (value)
        {
            _takeId++;
            StatusText = IsPlaying
                ? "Recording: play notes on the selected channel."
                : "Record is on: press Play and play notes on the selected channel.";
        }
        else
            FinishAllRecordedNotes();
    }

    /// <summary>
    /// Where in the song the player is right now, as they hear it: the audio thread's position minus the output
    /// latency (the speakers lag the engine by a few buffers). Wraps around inside the loop.
    /// </summary>
    private int HeardTick()
    {
        int tick = _engine.CurrentTick;
        int loopStart = Song.LoopStart * Song.TicksPerBar, loopEnd = Song.LoopEnd * Song.TicksPerBar;
        int latencyTicks = (int)Math.Round(_engine.LatencySeconds / Song.SecondsPerTick);
        // During the count-in, or so early in the first pass that the song hasn't reached the speakers yet:
        // the note belongs at the start (not wrapped round to the loop's end).
        if (tick < 0 || _engine.IsCountingIn || _engine.TicksPlayed <= latencyTicks)
            return loopStart;
        tick -= latencyTicks;
        if (tick < loopStart)
            tick += loopEnd - loopStart;
        return Math.Clamp(tick, loopStart, loopEnd - 1);
    }

    private void StartRecordedNote(int key, Channel channel, int pitch, double velocity) =>
        _recording[key] = new HeldNote(channel, pitch, velocity, HeardTick());

    private void FinishRecordedNote(int key)
    {
        if (!_recording.Remove(key, out var held))
            return;
        int loopStart = Song.LoopStart * Song.TicksPerBar, loopEnd = Song.LoopEnd * Song.TicksPerBar;
        int start = held.StartTick, end = HeardTick();
        if (end <= start)
            end = loopEnd; // the loop wrapped while the key was held: the note lasts to the loop's end

        if (Quantize)
        {
            int grid = Song.GridTicks;
            int length = Math.Max(grid, (int)Math.Round((double)(end - start) / grid) * grid);
            start = (int)Math.Round((double)start / grid) * grid;
            if (start >= loopEnd)
                start = loopStart; // played just before the loop restarted: belongs at its start
            end = start + length;
        }

        var channel = held.Channel;
        int bar = Math.Min(start / Song.TicksPerBar, Song.BarCount - 1);
        var note = new Note(held.Pitch, start - bar * Song.TicksPerBar, Math.Max(1, end - start), held.Velocity);
        if (!Song.Channels.Contains(channel) || bar >= channel.Sequence.Length)
            return; // the channel was deleted mid-take
        EditChannel(channel, bar, "Record", () => EnsurePattern(channel, bar).Add(note), mergeKey: $"take {_takeId}");
    }

    private void FinishAllRecordedNotes()
    {
        foreach (int key in _recording.Keys.ToList())
            FinishRecordedNote(key);
    }

    // ---- MIDI keyboard ---------------------------------------------------------------------------

    private readonly BadBox.Midi.IMidiKeyboard? _midi;

    public const string NoMidiDevice = "No MIDI keyboard";

    /// <summary>MIDI inputs to choose from; the first entry means none.</summary>
    [ObservableProperty] public partial IReadOnlyList<string> MidiDevices { get; private set; } = [NoMidiDevice];

    [ObservableProperty] public partial string SelectedMidiDevice { get; set; } = NoMidiDevice;

    /// <summary>Looks for connected MIDI keyboards again (when the list is opened: devices come and go).</summary>
    public void RefreshMidiDevices()
    {
        if (_midi is null)
            return;
        var names = _midi.DeviceNames();
        MidiDevices = [NoMidiDevice, .. names];
        if (_midi.UnavailableReason is { } reason)
            StatusText = reason;
    }

    partial void OnSelectedMidiDeviceChanged(string value)
    {
        if (_midi is null)
            return;
        if (value is null or NoMidiDevice)
        {
            _midi.Close();
            return;
        }
        StatusText = _midi.Open(value, out string error) ? $"Listening to {value}." : error;
    }

    private void OnMidiNoteOn(int pitch, int velocity) => Dispatcher.UIThread.Post(() => MidiNoteDown(pitch, velocity));
    private void OnMidiNoteOff(int pitch) => Dispatcher.UIThread.Post(() => MidiNoteUp(pitch));

    // ---- Shortcuts: routed to whichever area was used last ------------------------------------

    public enum Area { Sequence, Roll }

    /// <summary>The area that was clicked last; copy, paste, delete and the arrow keys act there.</summary>
    [ObservableProperty] public partial Area ActiveArea { get; set; } = Area.Roll;

    public void Copy() { if (ActiveArea == Area.Roll) Roll.Copy(); else CopyCells(); }
    public void Cut() { if (ActiveArea == Area.Roll) Roll.Cut(); else { CopyCells(); ClearCells(); } }
    public void Paste() { if (ActiveArea == Area.Roll) Roll.Paste(); else PasteCells(); }
    public void DeleteSelection() { if (ActiveArea == Area.Roll) Roll.DeleteSelection(); else ClearCells(); }
    public void SelectAll() { if (ActiveArea == Area.Roll) Roll.SelectAll(); else SelectAllCells(); }
    public void Duplicate() { if (ActiveArea == Area.Roll) Roll.Duplicate(); }

    public void Escape()
    {
        Roll.ClearSelection();
        ClearRange();
    }

    /// <summary>Arrow keys. Roll: up/down transpose (big = octave), left/right move by the grid. Sequence: move the selected box.</summary>
    public void Arrow(int dx, int dy, bool big)
    {
        if (ActiveArea == Area.Roll)
        {
            if (dy != 0)
                Roll.Transpose(-dy * (big ? 12 : 1));
            else
                Roll.Nudge(dx);
            return;
        }
        if (SelectedCell is not { } cell)
            return;
        int row = Math.Clamp(cell.Row.Index + dy, 0, Channels.Count - 1);
        int bar = Math.Clamp(cell.Bar + dx, 0, Song.BarCount - 1);
        SelectCell(Channels[row].Cells[bar]);
    }

    // ---- Sequence: range selection, copy/paste, bars -----------------------------------------

    private (int Row, int Bar)? _rangeAnchor;
    private (int Row, int Bar) _rangeEnd;
    private static int[][]? s_cellClipboard; // [row][bar] pattern numbers

    /// <summary>Clicking a box: plain click selects it; with Shift, extends a rectangular range from the last one.</summary>
    public void ClickCell(SequenceCellViewModel cell, bool shift)
    {
        ActiveArea = Area.Sequence;
        if (shift && SelectedCell is { } anchor)
        {
            _rangeAnchor ??= (anchor.Row.Index, anchor.Bar);
            _rangeEnd = (cell.Row.Index, cell.Bar);
            ShowRange();
            return;
        }
        ClearRange();
        SelectCell(cell);
    }

    private ((int Row, int Bar) TopLeft, (int Row, int Bar) BottomRight) Range()
    {
        if (_rangeAnchor is not { } a)
        {
            var c = SelectedCell!;
            return ((c.Row.Index, c.Bar), (c.Row.Index, c.Bar));
        }
        return ((Math.Min(a.Row, _rangeEnd.Row), Math.Min(a.Bar, _rangeEnd.Bar)),
                (Math.Max(a.Row, _rangeEnd.Row), Math.Max(a.Bar, _rangeEnd.Bar)));
    }

    private void ShowRange()
    {
        var (from, to) = Range();
        foreach (var row in Channels)
            foreach (var cell in row.Cells)
                cell.IsInRange = _rangeAnchor is not null
                    && row.Index >= from.Row && row.Index <= to.Row && cell.Bar >= from.Bar && cell.Bar <= to.Bar;
    }

    private void ClearRange()
    {
        _rangeAnchor = null;
        ShowRange();
    }

    private void SelectAllCells()
    {
        if (SelectedCell is null)
            return;
        _rangeAnchor = (0, 0);
        _rangeEnd = (Channels.Count - 1, Song.BarCount - 1);
        ShowRange();
    }

    public void CopyCells()
    {
        if (SelectedCell is null)
            return;
        var (from, to) = Range();
        s_cellClipboard = [.. Enumerable.Range(from.Row, to.Row - from.Row + 1)
            .Select(r => Song.Channels[r].Sequence[from.Bar..(to.Bar + 1)])];
        StatusText = $"Copied {s_cellClipboard.Length * s_cellClipboard[0].Length} boxes.";
    }

    /// <summary>Pastes copied pattern numbers with the selected box as the top-left corner. Pasted bars share patterns with the originals.</summary>
    public void PasteCells()
    {
        if (SelectedCell is not { } cell || s_cellClipboard is not { } clip)
            return;
        int row0 = cell.Row.Index, bar0 = cell.Bar;
        EditStructure("Paste bars", () =>
        {
            for (int r = 0; r < clip.Length && row0 + r < Song.Channels.Count; r++)
            {
                var channel = Song.Channels[row0 + r];
                for (int b = 0; b < clip[r].Length && bar0 + b < Song.BarCount; b++)
                    channel.Sequence[bar0 + b] = Math.Min(clip[r][b], channel.Patterns.Count); // pattern must exist in this channel
            }
        });
    }

    public void ClearCells()
    {
        if (SelectedCell is null)
            return;
        var (from, to) = Range();
        EditStructure("Clear bars", () =>
        {
            for (int r = from.Row; r <= to.Row; r++)
                for (int b = from.Bar; b <= to.Bar; b++)
                    Song.Channels[r].Sequence[b] = 0;
        });
    }

    public void MakePatternUnique(SequenceCellViewModel cell)
    {
        var channel = cell.Row.Channel;
        if (channel.PatternAt(cell.Bar) is not { } pattern)
            return;
        EditChannel(channel, cell.Bar, "Make pattern unique", () =>
        {
            channel.Patterns.Add(pattern.Clone());
            channel.Sequence[cell.Bar] = channel.Patterns.Count;
        });
        StatusText = $"Bar {cell.Bar + 1} now has its own pattern {channel.Sequence[cell.Bar]}.";
    }

    /// <summary>Inserts an empty bar before <paramref name="bar"/> in every channel, moving later bars right.</summary>
    public void InsertBar(int bar)
    {
        if (Song.BarCount >= Song.MaxBars)
            return;
        EditStructure("Insert bar", () =>
        {
            foreach (var channel in Song.Channels)
                channel.Sequence = [.. channel.Sequence[..bar], 0, .. channel.Sequence[bar..]];
            if (Song.LoopStart == 0 && Song.LoopLength == Song.BarCount)
                Song.LoopLength++;
            Song.BarCount++;
        });
    }

    /// <summary>Removes a bar from every channel, moving later bars left.</summary>
    public void DeleteBar(int bar)
    {
        if (Song.BarCount <= 1)
            return;
        EditStructure("Delete bar", () =>
        {
            foreach (var channel in Song.Channels)
                channel.Sequence = [.. channel.Sequence[..bar], .. channel.Sequence[(bar + 1)..]];
            if (Song.LoopStart == 0 && Song.LoopLength == Song.BarCount)
                Song.LoopLength--;
            Song.BarCount--;
        });
    }

    // ---- Undo ---------------------------------------------------------------------------------

    public string UndoTip => History.NextUndoName is { } name ? $"Undo {name.ToLowerInvariant()} (Ctrl+Z)" : "Nothing to undo";
    public string RedoTip => History.NextRedoName is { } name ? $"Redo {name.ToLowerInvariant()} (Ctrl+Y)" : "Nothing to redo";

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => History.Undo();
    private bool CanUndo() => History.CanUndo;

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo() => History.Redo();
    private bool CanRedo() => History.CanRedo;

    private void OnHistoryChanged()
    {
        _editVersion++;
        foreach (var row in Channels)
            row.RefreshInstrument(); // type tag and wave icon follow the instrument
        OnPropertyChanged(nameof(PatternShareText));
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(WindowTitle));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(UndoTip));
        OnPropertyChanged(nameof(RedoTip));
        SyncAudio(); // every recorded edit, and every undo/redo, reaches the audio thread
    }

    private void SyncAudio()
    {
        if (IsPlaying)
            _engine.Sync(Song);
    }

    // ---- Transport ----------------------------------------------------------------------------

    /// <summary>On: playing repeats the loop region. Off: the whole song plays once from bar 1, then stops.</summary>
    [ObservableProperty] public partial bool LoopPlayback { get; set; } = true;

    partial void OnLoopPlaybackChanged(bool value)
    {
        StatusText = value ? "Loop on: Play repeats the loop (drag across the bar numbers to change it)."
                           : "Loop off: Play plays the whole song once, from bar 1.";
        if (!IsPlaying)
            ShowStartPosition();
    }

    /// <summary>Where the song is, as bar.beat ("005.02"): the playhead while playing, else where Play starts.</summary>
    [ObservableProperty] public partial string PositionText { get; private set; } = "001.01";

    private void ShowPosition(int tick)
    {
        int ticksPerBar = Math.Max(1, Song.TicksPerBar);
        int bar = tick / ticksPerBar;
        int beat = tick % ticksPerBar / Song.TicksPerBeat;
        PositionText = $"{bar + 1:000}.{beat + 1:00}";
    }

    private void ShowStartPosition() => ShowPosition(LoopPlayback ? Song.LoopStart * Song.TicksPerBar : 0);

    partial void OnIsPlayingChanged(bool value)
    {
        if (!value)
            ShowStartPosition();
    }

    [RelayCommand]
    private void TogglePlay()
    {
        if (IsPlaying)
        {
            FinishAllRecordedNotes(); // notes still held when Stop is pressed end here
            _engine.Stop();
            _playheadTimer.Stop();
            IsPlaying = false;
            ShowPlayingBar(-1);
            Roll.SetPlayhead(-1);
        }
        else
        {
            _takeId++; // each run of the song is its own take (its own undo step)
            _engine.Play(Song, countInBars: IsRecording && CountIn ? 1 : 0, loop: LoopPlayback);
            if (IsRecording && CountIn)
                StatusText = "Count-in… recording starts on the next bar.";
            _playheadTimer.Start();
            IsPlaying = true;
        }
    }

    /// <summary>Stops playback (does nothing when already stopped, unlike Play/Stop).</summary>
    [RelayCommand]
    private void Stop()
    {
        if (IsPlaying)
            TogglePlay();
    }

    private void UpdatePlayhead()
    {
        if (_engine.HasReachedEnd)
        {
            // The song played once to its end. The UI stops; the audio is left to let the last notes ring out
            // (the next Play replaces it).
            FinishAllRecordedNotes();
            _playheadTimer.Stop();
            IsPlaying = false;
            ShowPlayingBar(-1);
            Roll.SetPlayhead(-1);
            return;
        }
        int tick = _engine.CurrentTick;
        if (tick < 0)
            return;
        int ticksPerBar = _engine.TicksPerBar;
        int bar = tick / ticksPerBar;
        ShowPlayingBar(bar);
        Roll.SetPlayhead(bar * Song.TicksPerBar + tick % ticksPerBar);
        ShowPosition(bar * Song.TicksPerBar + tick % ticksPerBar);
    }

    /// <summary>Highlights the column of the bar being played. Public so screenshots can fake playback.</summary>
    public void ShowPlayingBar(int bar)
    {
        if (bar == _playingBar)
            return;
        _playingBar = bar;
        foreach (var header in Bars)
            header.IsPlaying = header.Bar == bar;
        foreach (var row in Channels)
            foreach (var cell in row.Cells)
                cell.IsPlaying = cell.Bar == bar;
    }

    // ---- Files --------------------------------------------------------------------------------

    [RelayCommand]
    private async Task OpenSong()
    {
        if (_dialogs is null || !await ConfirmDiscardChangesAsync() || await _dialogs.PickSongToOpenAsync() is not { } file)
            return;
        await OpenFileAsync(file);
    }

    /// <summary>Opens a song from the recent files list.</summary>
    public async Task OpenRecentAsync(string path)
    {
        if (_dialogs is null || !await ConfirmDiscardChangesAsync())
            return;
        if (await _dialogs.SongFileFromPathAsync(path) is not { } file)
        {
            _recent?.Remove(path);
            StatusText = $"Can't find {Path.GetFileName(path)} any more; removed it from the recent list.";
            return;
        }
        await OpenFileAsync(file);
    }

    /// <summary>Recent songs (full paths, newest first).</summary>
    public IReadOnlyList<string> RecentFilePaths => _recent?.List() ?? [];

    [RelayCommand]
    private void ClearRecentFiles() => _recent?.Clear();

    private async Task OpenFileAsync(ISongFile file)
    {
        try
        {
            Song loaded;
            await using (var stream = await file.OpenReadAsync())
                loaded = SongSerializer.Load(stream);
            _files.AddOrUpdate(loaded, file);
            ReplaceSong(loaded, "Open song");
            MarkSaved(); // just opened: matches the file
            Remember(file);
            StatusText = $"Opened {file.Name}.";
        }
        catch (Exception ex)
        {
            StatusText = $"Could not open that file: {ex.Message}";
        }
    }

    private void Remember(ISongFile file)
    {
        if (file.LocalPath is { } path)
            _recent?.Add(path);
    }

    // Which file each song was opened from or saved to. Per song, so undoing New brings back the old song's
    // file too. A weak table, so songs that are no longer reachable (even through undo) can be freed.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Song, ISongFile> _files = [];

    /// <summary>The file the current song belongs to, or null if it was never saved.</summary>
    public ISongFile? CurrentFile => _files.TryGetValue(Song, out var file) ? file : null;

    /// <summary>The song's file name for the status bar.</summary>
    public string FileLabel => CurrentFile?.Name ?? "Not saved yet";

    [RelayCommand]
    private Task SaveSong() => SaveSongAsync();

    [RelayCommand]
    private Task SaveSongAs() => SaveSongAsAsync();

    /// <summary>
    /// Save (Ctrl+S): writes to the song's file without asking; the first time, asks where (Save as).
    /// True only if the song was actually written.
    /// </summary>
    public Task<bool> SaveSongAsync() => CurrentFile is { } file ? WriteSongAsync(file) : SaveSongAsAsync();

    /// <summary>Save as (Ctrl+Shift+S): asks where, writes, and from then on Save uses that file.</summary>
    public async Task<bool> SaveSongAsAsync()
    {
        if (_dialogs is null || await _dialogs.PickSongToSaveAsync(Song.Name + SongSerializer.FileExtension) is not { } file)
            return false;
        if (!await WriteSongAsync(file))
            return false;
        _files.AddOrUpdate(Song, file);
        return true;
    }

    private async Task<bool> WriteSongAsync(ISongFile file)
    {
        try
        {
            // Turn the song into bytes first: if that failed half-way, the file on disk would be untouched.
            using var buffer = new MemoryStream();
            SongSerializer.Save(Song, buffer);
            await using (var stream = await file.OpenWriteAsync())
            {
                // Empty it first: some platforms open an existing file without truncating it, and a shorter
                // song would leave the end of the old one behind (a corrupt file).
                if (stream.CanSeek)
                    stream.SetLength(0);
                buffer.Position = 0;
                await buffer.CopyToAsync(stream);
            }
            StatusText = $"Saved {file.Name}.";
            MarkSaved();
            Remember(file);
            return true;
        }
        catch (Exception ex)
        {
            StatusText = $"Could not save {file.Name}: {ex.Message}";
            return false;
        }
    }

    // ---- Unsaved changes ----------------------------------------------------------------------

    private long _savedStateId;
    private bool _changedOutsideHistory; // edits that aren't undo steps: names, mute/solo, grid

    /// <summary>
    /// True when the song differs from what was last saved (or opened). Undoing back to the saved
    /// state counts as no changes, because the undo history's state id is back where it was.
    /// </summary>
    public bool HasUnsavedChanges => History.StateId != _savedStateId || _changedOutsideHistory;

    /// <summary>Window title: song name, with a dot when there are unsaved changes.</summary>
    public string WindowTitle => $"{(string.IsNullOrWhiteSpace(Song.Name) ? "Untitled" : Song.Name)}{(HasUnsavedChanges ? " •" : "")} — BadBox";

    /// <summary>The current state now matches what's on disk (after saving or opening).</summary>
    private void MarkSaved()
    {
        _autosave?.DeleteOwn(); // the song is safe on disk: nothing to recover
        _autosavedVersion = _editVersion;
        _savedStateId = History.StateId;
        _changedOutsideHistory = false;
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(FileLabel));
    }

    /// <summary>
    /// Before the current song is closed or replaced: if it has unsaved changes, asks Save / Don't save / Cancel.
    /// True means go ahead (saved, or the user chose not to); false means stay (cancelled, or saving failed).
    /// </summary>
    public async Task<bool> ConfirmDiscardChangesAsync()
    {
        if (!HasUnsavedChanges || _dialogs is null)
            return true;
        return await _dialogs.AskToSaveChangesAsync(Song.Name) switch
        {
            SaveChoice.Save => await SaveSongAsync(),
            SaveChoice.DontSave => true,
            _ => false,
        };
    }

    private void MarkChangedOutsideHistory()
    {
        _editVersion++;
        _changedOutsideHistory = true;
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(WindowTitle));
    }

    private ExportOptions _exportOptions = ExportOptions.Default; // remembered for the next export

    /// <summary>Export (Ctrl+E): asks for options, then where, then renders in the background.</summary>
    [RelayCommand]
    private async Task ExportWav()
    {
        if (_dialogs is null || await _dialogs.AskExportOptionsAsync(_exportOptions) is not { } options)
            return;
        _exportOptions = options;
        var snapshot = SongSnapshot.From(Song); // taken here, so editing during the render is safe
        try
        {
            switch (options.Kind)
            {
                case ExportKind.Stems: await ExportStemsAsync(snapshot, options); break;
                case ExportKind.Midi: await ExportMidiAsync(); break;
                default: await ExportMixAsync(snapshot, options); break;
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Export failed: {ex.Message}";
        }
    }

    private async Task ExportMixAsync(SongSnapshot snapshot, ExportOptions options)
    {
        if (await _dialogs!.OpenWriteAsync(FileKind.Wav, SafeFileName(Song.Name) + ".wav") is not { } stream)
            return;
        StatusText = "Rendering…";
        var samples = await Task.Run(() => SongRenderer.Render(snapshot, options.SampleRate));
        await using (stream)
        {
            if (stream.CanSeek)
                stream.SetLength(0);
            WavWriter.Write(stream, samples, options.SampleRate, 2, options.Format, dither: options.Format == WavFormat.Pcm16);
        }
        StatusText = $"Exported {samples.Length / 2.0 / options.SampleRate:0.0} s of audio.";
    }

    private async Task ExportMidiAsync()
    {
        if (await _dialogs!.OpenWriteAsync(FileKind.Midi, SafeFileName(Song.Name) + BadBox.Midi.MidiFiles.FileExtension) is not { } stream)
            return;
        await using (stream)
        {
            if (stream.CanSeek)
                stream.SetLength(0);
            BadBox.Midi.MidiFiles.Export(Song, stream);
        }
        StatusText = $"Exported a MIDI file with {Song.Channels.Count} tracks.";
    }

    /// <summary>Import MIDI: a new song from a .mid file's notes. Undoable like Open, and unsaved until you save it.</summary>
    [RelayCommand]
    private async Task ImportMidi()
    {
        if (_dialogs is null || !await ConfirmDiscardChangesAsync() || await _dialogs.OpenReadAsync(FileKind.Midi) is not { } stream)
            return;
        try
        {
            BadBox.Midi.MidiImport import;
            await using (stream)
                import = BadBox.Midi.MidiFiles.Import(stream, "Imported MIDI");
            ReplaceSong(import.Song, "Import MIDI");
            MarkChangedOutsideHistory(); // not saved as a BadBox song yet
            StatusText = $"Imported {import.Song.Channels.Count} parts, {import.Song.BarCount} bars."
                + (import.Warnings.Count > 0 ? " Note: " + string.Join(" ", import.Warnings) : "");
        }
        catch (Exception ex)
        {
            StatusText = $"Could not import that MIDI file: {ex.Message}";
        }
    }

    private async Task ExportStemsAsync(SongSnapshot snapshot, ExportOptions options)
    {
        if (await _dialogs!.PickExportFolderAsync() is not { } folder)
            return;
        var names = Song.Channels.Select(c => c.Name).ToList();
        var stems = await Task.Run(() => SongRenderer.RenderStems(snapshot, options.SampleRate, (n, total, channel) =>
            Dispatcher.UIThread.Post(() => StatusText = $"Rendering stem {n} of {total}: {names[channel]}…")));

        foreach (var (channel, samples) in stems)
        {
            string fileName = $"{channel + 1:00} {SafeFileName(names[channel])}.wav";
            await using var stream = await folder.CreateFileAsync(fileName);
            if (stream.CanSeek)
                stream.SetLength(0);
            WavWriter.Write(stream, samples, options.SampleRate, 2, options.Format, dither: options.Format == WavFormat.Pcm16);
        }
        StatusText = $"Exported {stems.Count} stems to {folder.Name}.";
    }

    /// <summary>
    /// A name that's safe as a file name on Windows, macOS and Linux (channel and song names are free text).
    /// Checked against Windows' rules explicitly, since this may run (and be tested) on another system.
    /// </summary>
    public static string SafeFileName(string name)
    {
        var cleaned = new string([.. name.Select(c => "<>:\"/\\|?*".Contains(c) || char.IsControl(c) ? '_' : c)]).Trim().TrimEnd('.');
        return cleaned.Length == 0 ? "Untitled" : cleaned;
    }

    /// <summary>The first song, at startup: nothing to undo back to.</summary>
    private void LoadSong(Song song)
    {
        SetSong(song);
        History.Clear();
        MarkSaved(); // the built-in demo: nothing of yours to lose yet
    }

    /// <summary>
    /// Swaps in another song (New, Open) as an undo step: Ctrl+Z brings the previous song back, so there's
    /// no "are you sure?" dialog. Older undo steps keep working, because they point at the old song's
    /// objects, which come back with it.
    /// </summary>
    private void ReplaceSong(Song song, string undoName)
    {
        var previous = Song;
        SetSong(song);
        History.Push(undoName, () => SetSong(previous), () => SetSong(song));
    }

    [RelayCommand] private Task NewEmptySong() => NewSong(SongTemplates.Empty(), "an empty song");
    [RelayCommand] private Task NewDemoSong() => NewSong(DemoSong.Create(), "the demo song");

    private async Task NewSong(Song song, string description)
    {
        if (!await ConfirmDiscardChangesAsync())
            return;
        ReplaceSong(song, "New song");
        MarkSaved(); // a fresh song has nothing to lose; any edit from here on counts
        StatusText = $"Started {description}. Changed your mind? Undo (Ctrl+Z) brings the previous song back.";
    }

    private void SetSong(Song song)
    {
        if (IsPlaying)
            TogglePlay();

        Song = song;
        SelectedCell = null; // the editor panel stays and switches to the new song's channel
        RebuildGrid();

        OnPropertyChanged(nameof(SongName));
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(FileLabel));
        OnPropertyChanged(nameof(Tempo));
        OnPropertyChanged(nameof(Bpm));
        OnPropertyChanged(nameof(MasterVolume));
        OnPropertyChanged(nameof(SelectedGrid));
        OnPropertyChanged(nameof(SelectedKey));
        OnPropertyChanged(nameof(SelectedScale));
        OnPropertyChanged(nameof(GridTicks));
        OnPropertyChanged(nameof(TicksPerBeat));
    }

    // ---- Theme --------------------------------------------------------------------------------

    partial void OnSelectedThemeChanged(ThemeInfo value)
    {
        if (value != _themes.Current)
            _themes.Apply(value);
    }

    private void OnThemeChanged()
    {
        foreach (var row in Channels)
            row.RefreshTheme(_themes);
        OnPropertyChanged(nameof(SelectedChannelBrush));
    }

    // ---- Autosave and crash recovery -----------------------------------------------------------

    public static readonly TimeSpan AutosaveInterval = TimeSpan.FromSeconds(30);

    private readonly AutosaveStore? _autosave;
    private readonly RecentFiles? _recent;
    private readonly DispatcherTimer? _autosaveTimer;
    private long _editVersion;      // goes up with every change, saved or not
    private long _autosavedVersion; // the version the current autosave holds

    /// <summary>"Autosaved 14:32" in the status bar, so you can see it's working.</summary>
    [ObservableProperty] public partial string AutosaveStatus { get; private set; } = "";

    /// <summary>
    /// Writes the unsaved song to the autosave folder if it changed since the last autosave. Called every
    /// <see cref="AutosaveInterval"/>. With nothing unsaved, removes the autosave instead.
    /// </summary>
    public void AutosaveNow(DateTime? nowUtc = null)
    {
        if (_autosave is null || _editVersion == _autosavedVersion)
            return;
        _autosavedVersion = _editVersion;
        if (!HasUnsavedChanges)
        {
            _autosave.DeleteOwn();
            return;
        }
        try
        {
            var now = nowUtc ?? DateTime.UtcNow;
            _autosave.Write(SongSerializer.ToJson(Song), Song.Name, CurrentFile?.LocalPath, now);
            AutosaveStatus = $"Autosaved {now.ToLocalTime():HH:mm}";
        }
        catch (Exception ex)
        {
            AutosaveStatus = "Autosave failed";
            StatusText = $"Autosave failed: {ex.Message}";
        }
    }

    /// <summary>
    /// At startup: if a BadBox crashed (or the power went) with unsaved work, offers it back. Restore loads it
    /// as unsaved changes (saving goes to the original file if it had one); Delete removes it; closing the
    /// question with the X keeps it for next time.
    /// </summary>
    public async Task OfferRecoveryAsync()
    {
        if (_autosave is null || _dialogs is null)
            return;
        var abandoned = _autosave.FindAbandoned();
        if (abandoned.Count == 0)
            return;
        var newest = abandoned[0];
        int older = abandoned.Count - 1;

        string when = newest.Info.SavedUtc.ToLocalTime().ToString("d MMM, HH:mm");
        bool? restore = await _dialogs.AskAsync("Restore unsaved work?",
            $"BadBox didn't close normally last time. There's an autosave of \"{newest.Info.SongName}\" from {when}.",
            "Restore", "Delete it");
        if (restore is null)
            return;

        if (restore == true)
        {
            try
            {
                var song = SongSerializer.FromJson(await File.ReadAllTextAsync(newest.SongPath));
                if (newest.Info.OriginalPath is { } path && await _dialogs.SongFileFromPathAsync(path) is { } original)
                    _files.AddOrUpdate(song, original);
                ReplaceSong(song, "Restore autosave");
                MarkChangedOutsideHistory(); // it's unsaved work: show the dot, ask before closing, keep autosaving
                StatusText = $"Restored \"{song.Name}\" from {when}. Save it to keep it.";
            }
            catch (Exception ex)
            {
                StatusText = $"Couldn't restore the autosave ({ex.Message}). It's kept in {_autosave.Folder}.";
                return;
            }
        }
        AutosaveStore.Delete(newest);
        if (older > 0)
            StatusText += $" {older} older autosave(s) will be offered next time.";
    }

    public void Dispose()
    {
        _playheadTimer.Stop();
        _autosaveTimer?.Stop();
        _autosave?.DeleteOwn(); // closing normally (the save question has been answered): nothing to recover
        _midi?.Dispose();
        _microphone?.Dispose();
        _themes.Changed -= OnThemeChanged;
        History.Changed -= OnHistoryChanged;
        _engine.Dispose();
    }
}
