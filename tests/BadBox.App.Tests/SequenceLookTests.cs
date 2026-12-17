using Avalonia.Headless.XUnit;
using BadBox.Core;

namespace BadBox.App.Tests;

/// <summary>What the redesigned sequence shows: selection, type tags, shared patterns, empty cells.</summary>
public class SequenceLookTests
{
    [AvaloniaFact]
    public void Selecting_a_cell_outlines_its_channel_and_bar()
    {
        var h = new Harness();
        var cell = h.ViewModel.Channels[2].Cells[5];

        h.ViewModel.ClickCell(cell, shift: false);

        Assert.True(h.ViewModel.Channels[2].IsSelected);
        Assert.Equal(1, h.ViewModel.Channels.Count(c => c.IsSelected));
        Assert.True(h.ViewModel.Bars[5].IsSelected);
        Assert.Equal(1, h.ViewModel.Bars.Count(b => b.IsSelected));
    }

    [AvaloniaFact]
    public void The_shared_pattern_note_lists_every_bar_that_plays_it()
    {
        var h = new Harness();
        var row = h.ViewModel.Channels[0];
        row.Channel.Sequence = [1, 2, 1, 3, 0, 2, 1, 3];

        h.ViewModel.ClickCell(row.Cells[1], shift: false);
        Assert.Equal("PATTERN 2 IS SHARED BY BARS 2 & 6", h.ViewModel.PatternShareText);

        h.ViewModel.ClickCell(row.Cells[0], shift: false);
        Assert.Equal("PATTERN 1 IS SHARED BY BARS 1, 3 & 7", h.ViewModel.PatternShareText);

        row.Channel.Sequence[3] = 4;
        h.ViewModel.ClickCell(row.Cells[3], shift: false);
        Assert.Equal("PATTERN 4 IS ONLY IN BAR 4", h.ViewModel.PatternShareText);

        h.ViewModel.ClickCell(row.Cells[4], shift: false);
        Assert.Equal("", h.ViewModel.PatternShareText);
        Assert.Equal("--", h.ViewModel.PatternNumberText);
        Assert.Equal("·", row.Cells[4].Display);
    }

    [AvaloniaFact]
    public void Type_tag_and_icon_follow_the_instrument()
    {
        var h = new Harness();
        var row = h.ViewModel.Channels[0];
        h.ViewModel.ClickCell(row.Cells[0], shift: false);
        Assert.Equal("CHIP", row.TypeLabel);

        h.ViewModel.Editor!.Type = BadBox.App.ViewModels.ChannelEditorViewModel.TypeOptions.First(o => o.Value == InstrumentType.Fm);
        Assert.Equal("FM", row.TypeLabel);

        h.ViewModel.UndoCommand.Execute(null);
        Assert.Equal("CHIP", row.TypeLabel);
    }
}
