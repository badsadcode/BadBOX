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
public sealed partial class MainViewModel : ViewModelBase, IChannelHost, IDisposable
{
    private static readonly TimeSpan QuickMerge = TimeSpan.FromSeconds(1.5);

    private readonly AudioEngine _engine;
    private readonly ThemeManager _themes;
    private readonly IFileDialogs? _dialogs;
    private readonly PresetStore _presets;
    private readonly DispatcherTimer _playheadTimer;
    private int _playingBar = -1;
    private int _gesture; // identifies one "add a note and drag it longer" gesture

    public MainViewModel(AudioEngine engine, ThemeManager themes, IFileDialogs? dialogs, PresetStore? presets = null)
    {
        _engine = engine;
        _themes = themes;
        _dialogs = dialogs;
        _presets = presets ?? PresetStore.Default;
        _themes.Changed += OnThemeChanged;
        SelectedTheme = themes.Current;
        _playheadTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Render, (_, _) => UpdatePlayhead());
        History.Changed += OnHistoryChanged;

        StatusText = engine.HasDevice
            ? "Click a box to edit that bar. Click the grid to add notes. Drag across bar numbers to set the loop."
            : $"No sound: {engine.OutputName}. You can still edit, save and export WAV.";
        LoadSong(DemoSong.Create());
    }

    public Song Song { get; private set; } = null!;
    public UndoHistory History { get; } = new();
    public ObservableCollection<ChannelRowViewModel> Channels { get; } = [];
    public ObservableCollection<BarHeaderViewModel> Bars { get; } = [];
    public IReadOnlyList<ThemeInfo> Themes => _themes.All;
    public string AudioOutputName => _engine.OutputName;

    public IReadOnlyList<GridOption> GridOptions { get; } =
    [
        new("1/4", 1), new("1/8", 2), new("1/8 triplet", 3), new("1/16", 4),
        new("1/16 triplet", 6), new("1/32", 8), new("1/32 triplet", 12), new("1/64", 16),
    ];

    [ObservableProperty] public partial ThemeInfo SelectedTheme { get; set; }
    [ObservableProperty] public partial bool IsPlaying { get; private set; }
    [ObservableProperty] public partial string StatusText { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionTitle), nameof(SelectedChannelBrush), nameof(PatternLabel))]
    public partial SequenceCellViewModel? SelectedCell { get; private set; }

    /// <summary>Instrument and mixer panel for the selected channel.</summary>
    [ObservableProperty] public partial ChannelEditorViewModel? Editor { get; private set; }

    /// <summary>Notes of the pattern under the selected cell; what the piano roll shows.</summary>
    [ObservableProperty] public partial ImmutableArray<Note> SelectedNotes { get; private set; } = ImmutableArray<Note>.Empty;

    /// <summary>Tick within the selected bar that is playing right now, or -1.</summary>
    [ObservableProperty] public partial int PlayheadTick { get; set; } = -1;

    public int TicksPerBar => Song.TicksPerBar;
    public int TicksPerBeat => Song.TicksPerBeat;
    public int GridTicks => Song.GridTicks;

    public string SelectionTitle => SelectedCell is { } cell ? $"{cell.Row.Name} · bar {cell.Bar + 1}" : "";
    public string PatternLabel => SelectedCell is { PatternNumber: > 0 } cell ? $"Pattern {cell.PatternNumber}" : "Empty";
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
        set { Song.Name = value; OnPropertyChanged(); }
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
            OnPropertyChanged();
            OnPropertyChanged(nameof(GridTicks));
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
        if (SelectedCell?.Row == row)
            OnPropertyChanged(nameof(SelectionTitle));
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
        RefreshLoop();

        OnPropertyChanged(nameof(BarCount));
        OnPropertyChanged(nameof(BeatsPerBar));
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
        SelectedCell = cell;
        if (Editor is null)
            Editor = new ChannelEditorViewModel(cell.Row.Channel, History, FocusChannel);
        else
            Editor.ShowChannel(cell.Row.Channel);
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
        cell.RefreshAppearance();
        if (cell != SelectedCell)
        {
            SelectCell(cell);
            return;
        }
        RefreshSelectedNotes();
        OnPropertyChanged(nameof(PatternLabel));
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

    // ---- Note editing (called by the piano roll) ----------------------------------------------

    public void AddNote(Note note)
    {
        if (SelectedCell is not { } cell)
            return;
        var channel = cell.Row.Channel;
        int bar = cell.Bar;
        int numberBefore = channel.Sequence[bar];
        var pattern = EnsurePattern(channel, bar);
        int numberAfter = channel.Sequence[bar];

        pattern.Add(note);
        ShowEdit(channel, bar);
        Preview(channel, note);

        History.Push("Add note",
            () => { pattern.Remove(note); SetPatternNumber(channel, bar, numberBefore); },
            () => { SetPatternNumber(channel, bar, numberAfter); pattern.Add(note); ShowEdit(channel, bar); },
            mergeKey: $"note gesture {++_gesture}");
    }

    public void RemoveNote(Note note)
    {
        if (SelectedCell is not { } cell || cell.Row.Channel.PatternAt(cell.Bar) is not { } pattern || !pattern.Remove(note))
            return;
        var channel = cell.Row.Channel;
        int bar = cell.Bar;
        ShowEdit(channel, bar);
        History.Push("Delete note",
            () => { pattern.Add(note); ShowEdit(channel, bar); },
            () => { pattern.Remove(note); ShowEdit(channel, bar); });
    }

    public void ResizeNote(Note oldNote, Note newNote)
    {
        if (SelectedCell is not { } cell || cell.Row.Channel.PatternAt(cell.Bar) is not { } pattern)
            return;
        var channel = cell.Row.Channel;
        int bar = cell.Bar;
        pattern.Replace(oldNote, newNote);
        ShowEdit(channel, bar);
        History.Push("Resize note",
            () => { pattern.Replace(newNote, oldNote); ShowEdit(channel, bar); },
            () => { pattern.Replace(oldNote, newNote); ShowEdit(channel, bar); },
            mergeKey: $"note gesture {_gesture}");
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
        _engine.Preview(channel, note.Pitch, seconds);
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

    [RelayCommand]
    private void TogglePlay()
    {
        if (IsPlaying)
        {
            _engine.Stop();
            _playheadTimer.Stop();
            IsPlaying = false;
            ShowPlayingBar(-1);
            PlayheadTick = -1;
        }
        else
        {
            _engine.Play(Song);
            _playheadTimer.Start();
            IsPlaying = true;
        }
    }

    private void UpdatePlayhead()
    {
        int tick = _engine.CurrentTick;
        if (tick < 0)
            return;
        int ticksPerBar = _engine.TicksPerBar;
        int bar = tick / ticksPerBar;
        ShowPlayingBar(bar);
        PlayheadTick = SelectedCell?.Bar == bar ? tick % ticksPerBar : -1;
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
        if (_dialogs is null || await _dialogs.OpenReadAsync(FileKind.Song) is not { } stream)
            return;
        try
        {
            await using (stream)
                LoadSong(SongSerializer.Load(stream));
            StatusText = $"Opened \"{Song.Name}\".";
        }
        catch (Exception ex)
        {
            StatusText = $"Could not open that file: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task SaveSong()
    {
        if (_dialogs is null || await _dialogs.OpenWriteAsync(FileKind.Song, Song.Name + SongSerializer.FileExtension) is not { } stream)
            return;
        try
        {
            await using (stream)
                SongSerializer.Save(Song, stream);
            StatusText = $"Saved \"{Song.Name}\".";
        }
        catch (Exception ex)
        {
            StatusText = $"Could not save: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ExportWav()
    {
        if (_dialogs is null || await _dialogs.OpenWriteAsync(FileKind.Wav, Song.Name + ".wav") is not { } stream)
            return;
        try
        {
            StatusText = "Rendering…";
            var snapshot = SongSnapshot.From(Song); // taken here, so editing during the render is safe
            var samples = await Task.Run(() => SongRenderer.Render(snapshot));
            await using (stream)
                WavWriter.Write(stream, samples, SongRenderer.DefaultSampleRate, channels: 2);
            StatusText = $"Exported {samples.Length / 2.0 / SongRenderer.DefaultSampleRate:0.0} s of stereo audio.";
        }
        catch (Exception ex)
        {
            StatusText = $"Export failed: {ex.Message}";
        }
    }

    private void LoadSong(Song song)
    {
        if (IsPlaying)
            TogglePlay();

        Song = song;
        SelectedCell = null;
        Editor = null;
        RebuildGrid();
        History.Clear(); // undo steps point at the old song's objects

        OnPropertyChanged(nameof(SongName));
        OnPropertyChanged(nameof(Tempo));
        OnPropertyChanged(nameof(MasterVolume));
        OnPropertyChanged(nameof(SelectedGrid));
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

    public void Dispose()
    {
        _playheadTimer.Stop();
        _themes.Changed -= OnThemeChanged;
        History.Changed -= OnHistoryChanged;
        _engine.Dispose();
    }
}
