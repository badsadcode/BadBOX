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

public sealed partial class MainViewModel : ViewModelBase, IDisposable
{
    private readonly AudioEngine _engine;
    private readonly ThemeManager _themes;
    private readonly IFileDialogs? _dialogs;
    private readonly DispatcherTimer _playheadTimer;
    private int _playingBar = -1;

    public MainViewModel(AudioEngine engine, ThemeManager themes, IFileDialogs? dialogs)
    {
        _engine = engine;
        _themes = themes;
        _dialogs = dialogs;
        _themes.Changed += OnThemeChanged;
        SelectedTheme = themes.Current;
        _playheadTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Render, (_, _) => UpdatePlayhead());
        History.Changed += OnHistoryChanged;

        StatusText = engine.HasDevice
            ? "Click a box in the sequence to edit that bar. Click the grid to add notes, click a note to remove it."
            : $"No sound: {engine.OutputName}. You can still edit, save and export WAV.";
        LoadSong(DemoSong.Create());
    }

    public Song Song { get; private set; } = null!;
    public UndoHistory History { get; } = new();
    public ObservableCollection<ChannelRowViewModel> Channels { get; } = [];
    public ObservableCollection<BarHeaderViewModel> Bars { get; } = [];
    public IReadOnlyList<ThemeInfo> Themes => _themes.All;
    public IReadOnlyList<Waveform> Waveforms { get; } = Enum.GetValues<Waveform>();
    public string AudioOutputName => _engine.OutputName;

    [ObservableProperty] public partial ThemeInfo SelectedTheme { get; set; }
    [ObservableProperty] public partial bool IsPlaying { get; private set; }
    [ObservableProperty] public partial string StatusText { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionTitle), nameof(SelectedChannelBrush), nameof(SelectedWaveform), nameof(PatternLabel))]
    public partial SequenceCellViewModel? SelectedCell { get; private set; }

    /// <summary>Notes of the pattern under the selected cell; what the piano roll shows.</summary>
    [ObservableProperty] public partial ImmutableArray<Note> SelectedNotes { get; private set; } = ImmutableArray<Note>.Empty;

    /// <summary>Step within the selected bar that is playing right now, or -1.</summary>
    [ObservableProperty] public partial int PlayheadStep { get; set; } = -1;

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
            // Clicking the arrows a few times in a row is one undo step.
            History.Push("Change tempo", () => SetTempo(from), () => SetTempo(to),
                mergeKey: "tempo", mergeWindow: TimeSpan.FromSeconds(1.5));
        }
    }

    private void SetTempo(double bpm)
    {
        Song.Tempo = bpm;
        OnPropertyChanged(nameof(Tempo));
    }

    public int StepsPerBar => Song.StepsPerBar;
    public int StepsPerBeat => Song.StepsPerBeat;

    public string SelectionTitle => SelectedCell is { } cell ? $"{cell.Row.Name} · bar {cell.Bar + 1}" : "";
    public string PatternLabel => SelectedCell is { PatternNumber: > 0 } cell ? $"Pattern {cell.PatternNumber}" : "Empty";
    public IBrush SelectedChannelBrush => SelectedCell?.Row.Brush ?? Brushes.Transparent;

    public Waveform SelectedWaveform
    {
        get => SelectedCell?.Row.Channel.Instrument.Waveform ?? Waveform.Square;
        set
        {
            if (SelectedCell is not { } cell || value == SelectedWaveform)
                return;
            var instrument = cell.Row.Channel.Instrument;
            var from = instrument.Waveform;
            instrument.Waveform = value;
            OnPropertyChanged();
            History.Push("Change waveform",
                () => { instrument.Waveform = from; ShowEdit(cell); },
                () => { instrument.Waveform = value; ShowEdit(cell); });
        }
    }

    // ---- Sequence -------------------------------------------------------------------------

    public void SelectCell(SequenceCellViewModel cell)
    {
        if (SelectedCell is not null)
            SelectedCell.IsSelected = false;
        cell.IsSelected = true;
        SelectedCell = cell;
        RefreshSelectedNotes();
    }

    /// <summary>Scroll wheel / buttons: step a cell's pattern number. Going past the last pattern creates a new empty one.</summary>
    public void ChangePattern(SequenceCellViewModel cell, int delta)
    {
        var channel = cell.Row.Channel;
        int from = cell.PatternNumber;
        int to = Math.Clamp(from + delta, 0, channel.Patterns.Count + 1);
        if (to == from)
            return;
        // A newly created pattern stays in the list on undo: harmless, and it keeps pattern numbers stable.
        if (to > channel.Patterns.Count)
            channel.Patterns.Add(new Pattern());
        SetPatternNumber(cell, to);
        // A quick flurry of scroll-wheel clicks on one cell is a single undo step.
        History.Push("Change pattern", () => SetPatternNumber(cell, from), () => SetPatternNumber(cell, to),
            mergeKey: $"pattern {cell.Row.Index}:{cell.Bar}", mergeWindow: TimeSpan.FromSeconds(1));
    }

    private void SetPatternNumber(SequenceCellViewModel cell, int number)
    {
        cell.PatternNumber = number;
        if (cell == SelectedCell)
            ShowEdit(cell);
    }

    [RelayCommand] private void NextPattern() { if (SelectedCell is { } c) ChangePattern(c, +1); }
    [RelayCommand] private void PreviousPattern() { if (SelectedCell is { } c) ChangePattern(c, -1); }

    // ---- Note editing (called by the piano roll) -------------------------------------------

    // Identifies the current "add a note and drag it longer" gesture, so the whole gesture undoes in one go.
    private int _gesture;

    public void AddNote(Note note)
    {
        if (SelectedCell is not { } cell)
            return;
        int numberBefore = cell.PatternNumber;
        var pattern = EnsurePattern(cell);
        int numberAfter = cell.PatternNumber;

        pattern.Add(note);
        ShowEdit(cell);
        Preview(cell, note);

        History.Push("Add note",
            () => { pattern.Remove(note); cell.PatternNumber = numberBefore; ShowEdit(cell); },
            () => { cell.PatternNumber = numberAfter; pattern.Add(note); ShowEdit(cell); },
            mergeKey: $"note gesture {++_gesture}");
    }

    public void RemoveNote(Note note)
    {
        if (SelectedCell is not { } cell || PatternOf(cell) is not { } pattern || !pattern.Remove(note))
            return;
        ShowEdit(cell);
        History.Push("Delete note",
            () => { pattern.Add(note); ShowEdit(cell); },
            () => { pattern.Remove(note); ShowEdit(cell); });
    }

    public void ResizeNote(Note oldNote, Note newNote)
    {
        if (SelectedCell is not { } cell || PatternOf(cell) is not { } pattern)
            return;
        pattern.Replace(oldNote, newNote);
        ShowEdit(cell);
        History.Push("Resize note",
            () => { pattern.Replace(newNote, oldNote); ShowEdit(cell); },
            () => { pattern.Replace(oldNote, newNote); ShowEdit(cell); },
            mergeKey: $"note gesture {_gesture}");
    }

    /// <summary>Plays a pitch on the selected channel's instrument, e.g. when the keyboard column is clicked.</summary>
    public void Audition(int pitch)
    {
        if (SelectedCell is { } cell)
            Preview(cell, new Note(pitch, 0, 2));
    }

    private void Preview(SequenceCellViewModel cell, Note note)
    {
        // As long as the note, within limits: very short is hard to hear, very long gets annoying.
        double seconds = Math.Clamp(note.Length * Song.SecondsPerStep, 0.12, 0.6);
        _engine.Preview(cell.Row.Channel.Instrument, note.Pitch, seconds);
    }

    private static Pattern? PatternOf(SequenceCellViewModel cell) => cell.Row.Channel.PatternAt(cell.Bar);

    /// <summary>Drawing into an empty bar gives it a brand-new pattern, so you can just start drawing.</summary>
    private static Pattern EnsurePattern(SequenceCellViewModel cell)
    {
        if (PatternOf(cell) is { } existing)
            return existing;
        cell.Row.Channel.Patterns.Add(new Pattern());
        cell.PatternNumber = cell.Row.Channel.Patterns.Count;
        return PatternOf(cell)!;
    }

    /// <summary>Brings an edited cell into view (selects it) and refreshes everything shown for it.</summary>
    private void ShowEdit(SequenceCellViewModel cell)
    {
        if (cell != SelectedCell)
        {
            SelectCell(cell);
            return;
        }
        RefreshSelectedNotes();
        OnPropertyChanged(nameof(PatternLabel));
        OnPropertyChanged(nameof(SelectedWaveform));
    }

    private void RefreshSelectedNotes() =>
        SelectedNotes = SelectedCell is { } cell && PatternOf(cell) is { } pattern ? pattern.Notes : ImmutableArray<Note>.Empty;

    // ---- Undo -----------------------------------------------------------------------------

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
    }

    // ---- Transport ------------------------------------------------------------------------

    [RelayCommand]
    private void TogglePlay()
    {
        if (IsPlaying)
        {
            _engine.Stop();
            _playheadTimer.Stop();
            IsPlaying = false;
            ShowPlayingBar(-1);
            PlayheadStep = -1;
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
        int step = _engine.CurrentStep;
        if (step < 0)
            return;
        int bar = step / Song.StepsPerBar;
        ShowPlayingBar(bar);
        PlayheadStep = SelectedCell?.Bar == bar ? step % Song.StepsPerBar : -1;
    }

    /// <summary>Highlights the column of the bar being played. Exposed so screenshots can fake playback.</summary>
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

    // ---- Files ----------------------------------------------------------------------------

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
            var samples = await Task.Run(() => SongRenderer.Render(Song));
            await using (stream)
                WavWriter.Write(stream, samples, SongRenderer.DefaultSampleRate);
            StatusText = $"Exported {samples.Length / (double)SongRenderer.DefaultSampleRate:0.0} s of audio.";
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
        Channels.Clear();
        for (int i = 0; i < song.Channels.Count; i++)
            Channels.Add(new ChannelRowViewModel(song.Channels[i], i, song.BarCount, _themes, SelectCell));
        Bars.Clear();
        for (int bar = 0; bar < song.BarCount; bar++)
            Bars.Add(new BarHeaderViewModel(bar));

        OnPropertyChanged(nameof(SongName));
        OnPropertyChanged(nameof(Tempo));
        OnPropertyChanged(nameof(StepsPerBar));
        OnPropertyChanged(nameof(StepsPerBeat));
        History.Clear(); // undo steps point at the old song's objects
        if (Channels.Count > 0)
            SelectCell(Channels[0].Cells[0]);
    }

    // ---- Theme ----------------------------------------------------------------------------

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
