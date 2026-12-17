namespace BadBox.Core;

/// <summary>
/// Undo/redo stacks. Every edit is done first, then recorded with <see cref="Push"/> together with
/// how to undo and redo it. The history only calls those actions; it knows nothing about songs.
/// </summary>
/// <remarks>
/// Merging: edits pushed with the same merge key, one right after another, become a single undo step.
/// That turns "add a note, then drag it longer over 6 mouse moves" into one "Add note", and a burst of
/// tempo clicks into one "Change tempo". A merge window limits merging to edits close together in time.
/// </remarks>
public sealed class UndoHistory(Func<DateTime>? clock = null)
{
    public const int DefaultLimit = 500;

    private sealed record Entry(string Name, Action Undo, Action Redo, string? MergeKey, DateTime Time, long Id);

    private readonly Func<DateTime> _clock = clock ?? (() => DateTime.UtcNow);
    private readonly List<Entry> _undo = [];
    private readonly List<Entry> _redo = [];
    private Entry? _lastPushed; // only this entry can be merged into
    private bool _applying;
    private long _nextId;

    /// <summary>Raised whenever what can be undone or redone changes.</summary>
    public event Action? Changed;

    public int Limit { get; init; } = DefaultLimit;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public string? NextUndoName => _undo.Count > 0 ? _undo[^1].Name : null;
    public string? NextRedoName => _redo.Count > 0 ? _redo[^1].Name : null;

    /// <summary>
    /// Identifies the current state: it changes with every edit, and undo/redo return to earlier ids.
    /// Remember it when saving; "unsaved changes" is then simply "the id is different now".
    /// 0 means the state right after <see cref="Clear"/> (or the start).
    /// </summary>
    public long StateId => _undo.Count > 0 ? _undo[^1].Id : 0;

    /// <summary>Records an edit that has already been done.</summary>
    /// <param name="name">Short description for tooltips, e.g. "Add note".</param>
    /// <param name="mergeKey">Edits with the same key in a row merge into one step. Null never merges.</param>
    /// <param name="mergeWindow">Only merge if the previous edit was at most this long ago. Null = no time limit.</param>
    public void Push(string name, Action undo, Action redo, string? mergeKey = null, TimeSpan? mergeWindow = null)
    {
        if (_applying)
            throw new InvalidOperationException("Undo/redo actions must not record new history.");

        var now = _clock();
        _redo.Clear();

        if (mergeKey is not null && _lastPushed is { } top && top.MergeKey == mergeKey
            && (mergeWindow is null || now - top.Time <= mergeWindow))
        {
            // Undo newest-first, redo oldest-first.
            var merged = top with
            {
                Undo = () => { undo(); top.Undo(); },
                Redo = () => { top.Redo(); redo(); },
                Time = now,
                Id = ++_nextId, // a merged step is still a new state
            };
            _undo[^1] = merged;
            _lastPushed = merged;
        }
        else
        {
            var entry = new Entry(name, undo, redo, mergeKey, now, ++_nextId);
            _undo.Add(entry);
            _lastPushed = entry;
            if (_undo.Count > Limit)
                _undo.RemoveAt(0);
        }
        Changed?.Invoke();
    }

    public void Undo() => Move(_undo, _redo, e => e.Undo);

    public void Redo() => Move(_redo, _undo, e => e.Redo);

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _lastPushed = null;
        Changed?.Invoke();
    }

    private void Move(List<Entry> from, List<Entry> to, Func<Entry, Action> action)
    {
        if (from.Count == 0)
            return;
        var entry = from[^1];
        from.RemoveAt(from.Count - 1);
        _lastPushed = null; // an undone/redone step is closed: nothing merges into it any more

        _applying = true;
        try
        {
            action(entry)();
        }
        finally
        {
            _applying = false;
        }
        to.Add(entry);
        Changed?.Invoke();
    }
}
