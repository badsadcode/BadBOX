using BadBox.Core;

namespace BadBox.Tests;

public class UndoHistoryTests
{
    private DateTime _now = new(2026, 1, 1);
    private UndoHistory NewHistory() => new(() => _now);

    /// <summary>Applies "value = to" and records it, like the app does for real edits.</summary>
    private static void Set(UndoHistory history, Ref value, int to, string? key = null, TimeSpan? window = null)
    {
        int from = value.V;
        value.V = to;
        history.Push($"set {to}", () => value.V = from, () => value.V = to, key, window);
    }

    private sealed class Ref { public int V; }

    [Fact]
    public void Undo_and_redo_walk_back_and_forth()
    {
        var h = NewHistory();
        var x = new Ref();
        Set(h, x, 1);
        Set(h, x, 2);

        h.Undo();
        Assert.Equal(1, x.V);
        h.Undo();
        Assert.Equal(0, x.V);
        Assert.False(h.CanUndo);

        h.Redo();
        h.Redo();
        Assert.Equal(2, x.V);
        Assert.False(h.CanRedo);
    }

    [Fact]
    public void New_edit_after_undo_discards_redo()
    {
        var h = NewHistory();
        var x = new Ref();
        Set(h, x, 1);
        h.Undo();

        Set(h, x, 5);

        Assert.False(h.CanRedo);
        h.Undo();
        Assert.Equal(0, x.V);
    }

    [Fact]
    public void Same_merge_key_in_a_row_becomes_one_step()
    {
        var h = NewHistory();
        var x = new Ref();
        Set(h, x, 1, "drag");
        Set(h, x, 2, "drag");
        Set(h, x, 3, "drag");

        h.Undo();

        Assert.Equal(0, x.V);
        Assert.False(h.CanUndo);
        h.Redo();
        Assert.Equal(3, x.V);
    }

    [Fact]
    public void Different_key_in_between_stops_merging()
    {
        var h = NewHistory();
        var x = new Ref();
        Set(h, x, 1, "a");
        Set(h, x, 2, "b");
        Set(h, x, 3, "a");

        h.Undo();
        Assert.Equal(2, x.V);
    }

    [Fact]
    public void Merge_window_splits_edits_that_are_far_apart()
    {
        var h = NewHistory();
        var x = new Ref();
        var window = TimeSpan.FromSeconds(1);
        Set(h, x, 1, "tempo", window);
        _now += TimeSpan.FromMilliseconds(500);
        Set(h, x, 2, "tempo", window);   // merges
        _now += TimeSpan.FromSeconds(3);
        Set(h, x, 3, "tempo", window);   // new step

        h.Undo();
        Assert.Equal(2, x.V);
        h.Undo();
        Assert.Equal(0, x.V);
    }

    [Fact]
    public void Nothing_merges_into_a_step_that_was_undone_and_redone()
    {
        var h = NewHistory();
        var x = new Ref();
        Set(h, x, 1, "k");
        h.Undo();
        h.Redo();

        Set(h, x, 2, "k");
        h.Undo();

        Assert.Equal(1, x.V);
    }

    [Fact]
    public void Oldest_steps_fall_off_past_the_limit()
    {
        var h = new UndoHistory(() => _now) { Limit = 3 };
        var x = new Ref();
        for (int i = 1; i <= 5; i++)
            Set(h, x, i);

        while (h.CanUndo)
            h.Undo();

        Assert.Equal(2, x.V);
    }

    [Fact]
    public void Recording_history_from_inside_undo_is_a_bug_and_throws()
    {
        var h = NewHistory();
        h.Push("bad", () => h.Push("nested", () => { }, () => { }), () => { });

        Assert.Throws<InvalidOperationException>(h.Undo);
    }

    [Fact]
    public void Names_describe_the_next_step()
    {
        var h = NewHistory();
        h.Push("Add note", () => { }, () => { });
        Assert.Equal("Add note", h.NextUndoName);
        Assert.Null(h.NextRedoName);

        h.Undo();
        Assert.Null(h.NextUndoName);
        Assert.Equal("Add note", h.NextRedoName);
    }
}

public class UndoStateIdTests
{
    [Fact]
    public void State_id_changes_with_edits_and_returns_with_undo()
    {
        var h = new UndoHistory();
        long start = h.StateId;
        h.Push("a", () => { }, () => { });
        long afterA = h.StateId;
        h.Push("b", () => { }, () => { });

        Assert.NotEqual(start, afterA);
        Assert.NotEqual(afterA, h.StateId);
        h.Undo();
        Assert.Equal(afterA, h.StateId);
        h.Undo();
        Assert.Equal(start, h.StateId);
        h.Redo();
        Assert.Equal(afterA, h.StateId);
    }

    [Fact]
    public void A_merged_edit_is_a_new_state()
    {
        var h = new UndoHistory();
        h.Push("drag", () => { }, () => { }, mergeKey: "k");
        long saved = h.StateId;

        h.Push("drag", () => { }, () => { }, mergeKey: "k");

        Assert.NotEqual(saved, h.StateId);
    }

    [Fact]
    public void A_new_edit_after_undo_never_reuses_an_old_id()
    {
        var h = new UndoHistory();
        h.Push("a", () => { }, () => { });
        long savedAtA = h.StateId;
        h.Undo();

        h.Push("b", () => { }, () => { }); // different content, same stack depth as "a"

        Assert.NotEqual(savedAtA, h.StateId);
    }
}
