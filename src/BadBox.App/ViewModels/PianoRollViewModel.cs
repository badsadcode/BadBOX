using BadBox.Core;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BadBox.App.ViewModels;

/// <summary>
/// Everything the piano roll does, without any pixels: which bars are shown, which notes are selected,
/// and what mouse gestures and editing commands do. The PianoRoll control only draws this and forwards
/// pointer positions (already converted to ticks and pitches), so all of this is testable without a screen.
/// </summary>
/// <remarks>
/// Positions here are "view ticks": ticks from the start of the first visible bar. A note lives in one
/// bar's pattern; moving it past a bar line moves it into the next bar's pattern (created if empty).
/// Patterns can be shared by several bars, so a note can appear more than once in the view; it's selected
/// and edited once (by its pattern), using the bar it was clicked in as its position.
/// All edits go through <see cref="IRollHost.EditChannel"/>, which records them for undo.
/// </remarks>
public sealed partial class PianoRollViewModel(IRollHost host) : ObservableObject
{
    public const int LowestPitch = 24;  // C1
    public const int HighestPitch = 96; // C7
    public const int PitchCount = HighestPitch - LowestPitch + 1;

    /// <summary>A note identified by the pattern that holds it (notes are values, so this is how we tell them apart).</summary>
    public readonly record struct NoteKey(Pattern Pattern, Note Note);

    /// <summary>A note as drawn: where it is in the view and whether it's selected.</summary>
    public sealed record RollNote(int Bar, Pattern Pattern, Note Note, int ViewStart, bool IsSelected)
    {
        public int ViewEnd => ViewStart + Note.Length;
        public NoteKey Key => new(Pattern, Note);
    }

    /// <summary>A bar shown in the view, for the ruler above the roll.</summary>
    public sealed record BarInfo(int Bar, int ViewStart, int PatternNumber, bool IsShared);

    private enum Gesture { None, Resize, Move, Box, Erase }

    private sealed record Placed(Pattern Pattern, Note Note, int Bar, int ViewStart);

    // Clipboard is shared by all channels: copy a riff from the lead, paste it into the bass.
    private static List<(int Offset, Note Note)> s_clipboard = [];

    private readonly Dictionary<NoteKey, int> _selection = []; // note → bar it's treated as being in
    private Gesture _gesture;
    private int _gestureId;
    private int _anchorTick, _anchorPitch;
    private List<Placed> _originals = [];
    private List<Placed> _placed = [];
    private bool _placedAreOriginals; // duplicate-drag: originals stay, copies move
    private (int Ticks, int Pitches) _lastDelta;
    private bool _moved;
    private Placed? _reference;       // the note the gesture started on
    private int _cursorSongTick;

    /// <summary>Raised whenever anything drawn changes.</summary>
    public event Action? Changed;

    // ---- View ---------------------------------------------------------------------------------

    public static IReadOnlyList<int> ViewSizes { get; } = [1, 2, 4, 8];

    /// <summary>How many bars the roll shows at once (fewer if the song is shorter).</summary>
    [ObservableProperty] public partial int VisibleBars { get; set; } = 1;

    partial void OnVisibleBarsChanged(int value) => EnsureBarVisible(host.EditedChannel is null ? FirstBar : SelectedBar, force: true);

    public int FirstBar { get; private set; }
    public int ShownBars => Math.Max(1, Math.Min(VisibleBars, Song.BarCount));
    public int TicksPerBar => Song.TicksPerBar;
    public int TicksPerBeat => Song.TicksPerBeat;
    public int GridTicks => Song.GridTicks;
    public int ViewTicks => ShownBars * TicksPerBar;
    public int Key => Song.Key;
    public ScaleType Scale => Song.Scale;

    public IReadOnlyList<RollNote> Notes { get; private set; } = [];
    public IReadOnlyList<BarInfo> Bars { get; private set; } = [];

    /// <summary>Selection rectangle while shift-dragging: view ticks and pitches.</summary>
    public (int StartTick, int EndTick, int LowPitch, int HighPitch)? Box { get; private set; }

    /// <summary>Where paste and step input put notes, in view ticks; -1 when it's outside the view.</summary>
    public int CursorTick => ToView(_cursorSongTick) is var t && t >= 0 && t < ViewTicks ? t : -1;

    /// <summary>The cursor as a position in the whole song (ticks from bar 1), visible or not.</summary>
    public int CursorSongTick => _cursorSongTick;

    /// <summary>Makes exactly these notes the selection (e.g. notes just inserted from humming).</summary>
    public void Select(IEnumerable<(Pattern Pattern, Note Note, int Bar)> notes)
    {
        _selection.Clear();
        foreach (var (pattern, note, bar) in notes)
            _selection.TryAdd(new(pattern, note), bar);
        Refresh();
    }

    /// <summary>Playing position in view ticks, or -1.</summary>
    public int PlayheadTick { get; private set; } = -1;

    public bool HasSelection => _selection.Count > 0;
    public int SelectionCount => _selection.Count;
    public IEnumerable<NoteKey> SelectedNotes => _selection.Keys;

    private Song Song => host.Song;
    private int SelectedBar { get; set; }

    /// <summary>Shows <paramref name="bar"/>, scrolling the view only if it's not already visible.</summary>
    public void EnsureBarVisible(int bar, bool force = false)
    {
        SelectedBar = bar;
        int shown = ShownBars;
        if (force || bar < FirstBar || bar >= FirstBar + shown || FirstBar + shown > Song.BarCount)
            FirstBar = Math.Clamp(bar, 0, Math.Max(0, Song.BarCount - shown));
        if (bar < FirstBar || bar >= FirstBar + shown)
            FirstBar = Math.Clamp(bar - shown + 1, 0, Math.Max(0, Song.BarCount - shown));
        Refresh();
    }

    public void SetPlayhead(int songTick)
    {
        int tick = songTick < 0 ? -1 : ToView(songTick);
        int view = tick >= 0 && tick < ViewTicks ? tick : -1;
        if (view == PlayheadTick)
            return;
        PlayheadTick = view;
        Changed?.Invoke();
    }

    /// <summary>Re-reads the notes from the song (after any edit, undo, or selection change).</summary>
    public void Refresh()
    {
        var channel = host.EditedChannel;
        var notes = new List<RollNote>();
        var bars = new List<BarInfo>();
        if (channel is not null)
        {
            // Forget selected notes that no longer exist (e.g. after undo).
            foreach (var key in _selection.Keys.Where(k => !k.Pattern.Notes.Contains(k.Note)).ToList())
                _selection.Remove(key);

            for (int bar = FirstBar; bar < FirstBar + ShownBars && bar < Song.BarCount; bar++)
            {
                int viewStart = (bar - FirstBar) * TicksPerBar;
                int number = channel.Sequence[bar];
                bars.Add(new BarInfo(bar, viewStart, number, number > 0 && channel.Sequence.Count(n => n == number) > 1));
                if (channel.PatternAt(bar) is not { } pattern)
                    continue;
                foreach (var note in pattern.Notes)
                {
                    if (note.Start < TicksPerBar)
                        notes.Add(new RollNote(bar, pattern, note, viewStart + note.Start, _selection.ContainsKey(new(pattern, note))));
                }
            }
        }
        Notes = notes;
        Bars = bars;
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionCount));
        Changed?.Invoke();
    }

    // ---- Mouse --------------------------------------------------------------------------------

    /// <param name="tick">Pointer position in view ticks.</param>
    /// <param name="edgeTicks">How close to a note's end counts as grabbing its edge (depends on zoom).</param>
    public void PointerDown(int tick, int pitch, bool rightButton = false, bool shift = false, bool ctrl = false, int edgeTicks = 6)
    {
        if (host.EditedChannel is not { } channel || tick < 0 || tick >= ViewTicks)
            return;
        pitch = Math.Clamp(pitch, LowestPitch, HighestPitch);
        host.SelectBar(BarAt(tick));
        _gestureId++;
        _moved = false;
        _anchorTick = tick;
        _anchorPitch = pitch;
        var hit = NoteAt(tick, pitch);

        if (rightButton)
        {
            _gesture = Gesture.Erase;
            if (hit is not null)
                Erase(hit);
            return;
        }

        if (hit is not null)
        {
            if (shift)
            {
                if (!_selection.Remove(hit.Key))
                    _selection[hit.Key] = hit.Bar;
                _gesture = Gesture.None;
                Refresh();
                return;
            }
            if (!_selection.ContainsKey(hit.Key))
            {
                _selection.Clear();
                _selection[hit.Key] = hit.Bar;
            }
            _reference = new Placed(hit.Pattern, hit.Note, hit.Bar, hit.ViewStart);
            BeginDrag(tick >= hit.ViewEnd - Math.Max(1, Math.Min(edgeTicks, hit.Note.Length / 3)) ? Gesture.Resize : Gesture.Move,
                duplicate: ctrl);
            host.PreviewNote(channel, hit.Note.Pitch, hit.Note.Length, hit.Note.Velocity);
            Refresh();
            return;
        }

        if (shift)
        {
            _gesture = Gesture.Box;
            Box = (tick, tick, pitch, pitch);
            Refresh();
            return;
        }

        // Empty spot: a new note, one grid cell long. Dragging right makes it longer (same undo step).
        _selection.Clear();
        int start = Snap(tick);
        _cursorSongTick = ToSong(start);
        var note = new Note(pitch, 0, GridTicks, LastVelocity);
        Placed? added = null;
        host.EditChannel(channel, BarAt(start), "Add note", () => added = Place(channel, start, note), GestureKey);
        _selection[new(added!.Pattern, added.Note)] = added.Bar;
        _reference = added;
        BeginDrag(Gesture.Resize, duplicate: false);
        host.PreviewNote(channel, pitch, GridTicks, LastVelocity);
        Refresh();
    }

    public void PointerMove(int tick, int pitch)
    {
        if (host.EditedChannel is not { } channel)
            return;
        pitch = Math.Clamp(pitch, LowestPitch, HighestPitch);
        tick = Math.Clamp(tick, 0, ViewTicks - 1);

        switch (_gesture)
        {
            case Gesture.Move:
            {
                int dt = (int)Math.Round((double)(tick - _anchorTick) / GridTicks) * GridTicks;
                int dp = pitch - _anchorPitch;
                // Keep the whole group inside the view and the keyboard.
                dt = Math.Clamp(dt, -_originals.Min(o => o.ViewStart), ViewTicks - 1 - _originals.Max(o => o.ViewStart));
                dp = Math.Clamp(dp, LowestPitch - _originals.Min(o => o.Note.Pitch), HighestPitch - _originals.Max(o => o.Note.Pitch));
                if ((dt, dp) == _lastDelta)
                    return;
                bool pitchChanged = dp != _lastDelta.Pitches;
                _lastDelta = (dt, dp);
                _moved = true;
                Relocate(channel, _placedAreOriginals ? "Duplicate notes" : "Move notes",
                    o => (o.ViewStart + dt, o.Note with { Pitch = o.Note.Pitch + dp }), GestureKey);
                if (pitchChanged && _reference is { } r)
                    host.PreviewNote(channel, r.Note.Pitch + dp, r.Note.Length, r.Note.Velocity);
                break;
            }
            case Gesture.Resize when _reference is { } reference:
            {
                // The grabbed note ends at the grid line after the pointer; the others change by the same amount.
                int end = (tick / GridTicks + 1) * GridTicks;
                int delta = end - (reference.ViewStart + reference.Note.Length);
                if (delta == _lastDelta.Ticks)
                    return;
                _lastDelta = (delta, 0);
                _moved = true;
                Relocate(channel, "Resize notes", o =>
                {
                    int barEnd = (o.ViewStart / TicksPerBar + 1) * TicksPerBar;
                    int length = Math.Clamp(o.Note.Length + delta, Math.Min(GridTicks, barEnd - o.ViewStart), barEnd - o.ViewStart);
                    return (o.ViewStart, o.Note with { Length = length });
                }, GestureKey);
                break;
            }
            case Gesture.Box when Box is { } box:
                Box = (Math.Min(_anchorTick, tick), Math.Max(_anchorTick, tick) + 1, Math.Min(_anchorPitch, pitch), Math.Max(_anchorPitch, pitch));
                Refresh();
                break;
            case Gesture.Erase:
                if (NoteAt(tick, pitch) is { } hit)
                    Erase(hit);
                break;
        }
    }

    public void PointerUp()
    {
        if (_gesture == Gesture.Box && Box is { } box)
        {
            foreach (var note in Notes)
            {
                if (note.ViewStart < box.EndTick && note.ViewEnd > box.StartTick
                    && note.Note.Pitch >= box.LowPitch && note.Note.Pitch <= box.HighPitch)
                    _selection.TryAdd(note.Key, note.Bar);
            }
        }
        else if (_gesture == Gesture.Move && !_moved && _reference is { } clicked && _selection.Count > 1)
        {
            // A plain click (no drag) on one of several selected notes selects just that one.
            _selection.Clear();
            _selection[new(clicked.Pattern, clicked.Note)] = clicked.Bar;
        }
        _gesture = Gesture.None;
        Box = null;
        _reference = null;
        Refresh();
    }

    // ---- Commands (keyboard shortcuts) ---------------------------------------------------------

    public void SelectAll()
    {
        _selection.Clear();
        foreach (var note in Notes)
            _selection.TryAdd(note.Key, note.Bar);
        Refresh();
    }

    public void ClearSelection()
    {
        _selection.Clear();
        Refresh();
    }

    public void DeleteSelection()
    {
        if (host.EditedChannel is not { } channel || _selection.Count == 0)
            return;
        var doomed = _selection.Keys.ToList();
        host.EditChannel(channel, _selection.Values.Min(), doomed.Count == 1 ? "Delete note" : "Delete notes", () =>
        {
            foreach (var key in doomed)
                key.Pattern.Remove(key.Note);
        });
        _selection.Clear();
        Refresh();
    }

    /// <summary>Moves the selection up or down by semitones (arrow keys). Quick repeats are one undo step.</summary>
    public void Transpose(int semitones)
    {
        if (host.EditedChannel is not { } channel || _selection.Count == 0)
            return;
        BeginOneShot();
        int dp = Math.Clamp(semitones, LowestPitch - _originals.Min(o => o.Note.Pitch), HighestPitch - _originals.Max(o => o.Note.Pitch));
        if (dp == 0)
            return;
        Relocate(channel, "Transpose", o => (o.ViewStart, o.Note with { Pitch = o.Note.Pitch + dp }), "transpose", TimeSpan.FromSeconds(1));
        if (_placed.Count == 1)
            host.PreviewNote(channel, _placed[0].Note.Pitch, _placed[0].Note.Length, _placed[0].Note.Velocity);
    }

    /// <summary>Moves the selection earlier or later by whole grid steps (arrow keys).</summary>
    public void Nudge(int gridSteps)
    {
        if (host.EditedChannel is not { } channel || _selection.Count == 0)
            return;
        BeginOneShot();
        int dt = Math.Clamp(gridSteps * GridTicks, -_originals.Min(o => o.ViewStart), ViewTicks - 1 - _originals.Max(o => o.ViewStart));
        if (dt == 0)
            return;
        Relocate(channel, "Move notes", o => (o.ViewStart + dt, o.Note), "nudge", TimeSpan.FromSeconds(1));
    }

    /// <summary>Sets the velocity of every selected note.</summary>
    public void SetSelectionVelocity(double velocity)
    {
        if (host.EditedChannel is not { } channel || _selection.Count == 0)
            return;
        BeginOneShot();
        velocity = Math.Clamp(velocity, 0.05, 1);
        LastVelocity = velocity;
        Relocate(channel, "Change velocity", o => (o.ViewStart, o.Note with { Velocity = velocity }), "velocity", TimeSpan.FromSeconds(1));
    }

    /// <summary>Velocity lane: sets the velocity of the notes under the pointer (or the whole selection, if one of them is selected).</summary>
    public void PaintVelocity(int tick, double velocity, bool startOfStroke)
    {
        if (host.EditedChannel is not { } channel)
            return;
        if (startOfStroke)
            _gestureId++;
        velocity = Math.Round(Math.Clamp(velocity, 0.05, 1), 2);
        var under = Notes.Where(n => tick >= n.ViewStart && tick < Math.Max(n.ViewEnd, n.ViewStart + GridTicks)).ToList();
        if (under.Count == 0)
            return;
        var targets = under.Any(n => n.IsSelected)
            ? Notes.Where(n => n.IsSelected).GroupBy(n => n.Key).Select(g => g.First()).ToList()
            : under;
        if (targets.All(t => t.Note.Velocity == velocity))
            return;
        LastVelocity = velocity;
        bool keepSelection = targets.All(t => t.IsSelected);
        _originals = [.. targets.Select(t => new Placed(t.Pattern, t.Note, t.Bar, t.ViewStart))];
        _placed = [.. _originals];
        _placedAreOriginals = false;
        Relocate(channel, "Change velocity", o => (o.ViewStart, o.Note with { Velocity = velocity }), GestureKey, select: keepSelection);
    }

    public void Copy()
    {
        if (_selection.Count == 0)
            return;
        var notes = SelectedPlaced();
        int first = notes.Min(n => n.ViewStart);
        s_clipboard = [.. notes.Select(n => (n.ViewStart - first, n.Note))];
    }

    public void Cut()
    {
        Copy();
        DeleteSelection();
    }

    /// <summary>Pastes at the cursor (set by clicking the grid or the ruler) and moves the cursor past the pasted notes.</summary>
    public void Paste()
    {
        if (host.EditedChannel is not { } channel || s_clipboard.Count == 0)
            return;
        int at = CursorTick >= 0 ? CursorTick : 0;
        PasteAt(channel, at, "Paste");
    }

    /// <summary>Copies the selection to just after itself (Ctrl+D): quick way to repeat a phrase.</summary>
    public void Duplicate()
    {
        if (host.EditedChannel is not { } channel || _selection.Count == 0)
            return;
        var notes = SelectedPlaced();
        int first = notes.Min(n => n.ViewStart);
        int end = notes.Max(n => n.ViewStart + n.Note.Length);
        int length = (int)Math.Ceiling((double)(end - first) / GridTicks) * GridTicks;
        s_clipboard = [.. notes.Select(n => (n.ViewStart - first, n.Note))];
        PasteAt(channel, first + length, "Duplicate notes");
    }

    /// <summary>Moves the paste / step-input cursor (clicking the ruler above the roll).</summary>
    public void SetCursor(int tick)
    {
        _cursorSongTick = ToSong(Math.Clamp(Snap(tick), 0, ViewTicks - 1));
        Changed?.Invoke();
    }

    /// <summary>Step input: adds a note one grid cell long at the cursor. The cursor moves on with <see cref="AdvanceCursor"/>.</summary>
    public void InsertAtCursor(int pitch)
    {
        if (host.EditedChannel is not { } channel)
            return;
        int at = CursorTick >= 0 ? CursorTick : 0;
        _gestureId++;
        var note = new Note(Math.Clamp(pitch, LowestPitch, HighestPitch), 0, GridTicks, LastVelocity);
        int bar = BarAt(at);
                // Notes typed at the same cursor position (a chord) are one undo step.
        host.EditChannel(channel, bar, "Add note", () => Place(channel, at, note), $"step input {_cursorSongTick}");
        host.SelectBar(bar);
        Refresh();
    }

    /// <summary>Moves the cursor one grid cell on, following into the next bar (and scrolling the view if needed).</summary>
    public void AdvanceCursor()
    {
        _cursorSongTick = Math.Min(_cursorSongTick + GridTicks, Song.TotalTicks - 1);
        int bar = _cursorSongTick / TicksPerBar;
        if (bar < FirstBar || bar >= FirstBar + ShownBars)
            host.SelectBar(bar);
        Changed?.Invoke();
    }

    /// <summary>Velocity given to new notes: the last one set, so a quiet passage stays quiet as you write.</summary>
    public double LastVelocity { get; private set; } = 1;

    // ---- Helpers -------------------------------------------------------------------------------

    private string GestureKey => $"roll gesture {_gestureId}";

    private int ToSong(int viewTick) => FirstBar * TicksPerBar + viewTick;
    private int ToView(int songTick) => songTick - FirstBar * TicksPerBar;
    private int BarAt(int viewTick) => Math.Clamp(FirstBar + viewTick / TicksPerBar, 0, Song.BarCount - 1);
    private int Snap(int tick) => tick / GridTicks * GridTicks;

    /// <summary>The note under a point; selected notes win when notes overlap.</summary>
    private RollNote? NoteAt(int tick, int pitch) =>
        Notes.Where(n => n.Note.Pitch == pitch && tick >= n.ViewStart && tick < n.ViewEnd)
             .OrderByDescending(n => n.IsSelected).FirstOrDefault();

    /// <summary>The selection as positioned notes (using each note's remembered bar).</summary>
    private List<Placed> SelectedPlaced() =>
        [.. _selection.Select(s => new Placed(s.Key.Pattern, s.Key.Note, s.Value, (s.Value - FirstBar) * TicksPerBar + s.Key.Note.Start))];

    private void BeginDrag(Gesture gesture, bool duplicate)
    {
        _gesture = gesture;
        _originals = SelectedPlaced();
        _placed = [.. _originals];
        _placedAreOriginals = duplicate;
        _lastDelta = (0, 0);
    }

    private void BeginOneShot()
    {
        _gestureId++;
        _originals = SelectedPlaced();
        _placed = [.. _originals];
        _placedAreOriginals = false;
    }

    /// <summary>
    /// Takes the notes currently placed by this gesture out (unless they're the originals of a duplicate-drag),
    /// and puts transformed copies of the originals in. Calling it again with another transform replaces the
    /// previous result, which is how a drag can follow the mouse around and still be one undo step.
    /// </summary>
    private void Relocate(Channel channel, string undoName, Func<Placed, (int ViewStart, Note Note)> transform,
        string mergeKey, TimeSpan? mergeWindow = null, bool select = true)
    {
        var previous = _placed;
        bool keepPrevious = _placedAreOriginals;
        var result = new List<Placed>();
        int bar = _originals.Count > 0 ? _originals.Min(o => o.Bar) : SelectedBar;
        host.EditChannel(channel, bar, undoName, () =>
        {
            if (!keepPrevious)
                foreach (var p in previous)
                    p.Pattern.Remove(p.Note);
            foreach (var original in _originals)
            {
                var (viewStart, note) = transform(original);
                result.Add(Place(channel, viewStart, note));
            }
        }, mergeKey, mergeWindow);
        _placed = result;
        _placedAreOriginals = false;
        if (select)
        {
            _selection.Clear();
            foreach (var p in result)
                _selection.TryAdd(new(p.Pattern, p.Note), p.Bar);
        }
        Refresh();
    }

    /// <summary>
    /// Puts a note at a view position: works out the bar, gives an empty bar a new pattern, and shortens the
    /// note if it would run past the end of its bar. Returns where it went.
    /// </summary>
    private Placed Place(Channel channel, int viewStart, Note note)
    {
        int songTick = ToSong(Math.Clamp(viewStart, 0, ViewTicks - 1));
        int bar = Math.Min(songTick / TicksPerBar, Song.BarCount - 1);
        int start = songTick - bar * TicksPerBar;
        var placed = note with { Start = start, Length = Math.Clamp(note.Length, 1, TicksPerBar - start) };

        var pattern = channel.PatternAt(bar);
        if (pattern is null)
        {
            pattern = new Pattern();
            channel.Patterns.Add(pattern);
            channel.Sequence[bar] = channel.Patterns.Count;
        }
        pattern.Add(placed);
        return new Placed(pattern, placed, bar, (bar - FirstBar) * TicksPerBar + start);
    }

    private void Erase(RollNote hit)
    {
        var channel = host.EditedChannel!;
        // Right-clicking a selected note deletes the whole selection; otherwise just that note.
        var doomed = hit.IsSelected ? _selection.Keys.ToList() : [hit.Key];
        host.EditChannel(channel, hit.Bar, doomed.Count == 1 ? "Delete note" : "Delete notes", () =>
        {
            foreach (var key in doomed)
                key.Pattern.Remove(key.Note);
        }, GestureKey);
        foreach (var key in doomed)
            _selection.Remove(key);
        Refresh();
    }

    private void PasteAt(Channel channel, int at, string undoName)
    {
        _gestureId++;
        var clip = s_clipboard;
        var result = new List<Placed>();
        host.EditChannel(channel, BarAt(at), undoName, () =>
        {
            foreach (var (offset, note) in clip)
            {
                int start = at + offset;
                if (start < ViewTicks)
                    result.Add(Place(channel, start, note));
            }
        });
        _selection.Clear();
        foreach (var p in result)
            _selection.TryAdd(new(p.Pattern, p.Note), p.Bar);
        if (result.Count > 0)
            _cursorSongTick = ToSong(Math.Min(ViewTicks - 1, result.Max(p => p.ViewStart + p.Note.Length)));
        Refresh();
    }
}
