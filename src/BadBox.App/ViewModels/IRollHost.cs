using BadBox.Core;

namespace BadBox.App.ViewModels;

/// <summary>What the piano roll needs from the main view model, which owns the song and the undo history.</summary>
public interface IRollHost
{
    Song Song { get; }

    /// <summary>The channel being edited (the selected one), or null.</summary>
    Channel? EditedChannel { get; }

    /// <summary>Selects the edited channel's cell at <paramref name="bar"/> (title, pattern buttons and so on follow).</summary>
    void SelectBar(int bar);

    /// <summary>
    /// Runs <paramref name="change"/> on the channel's patterns and records it as one undo step
    /// (merged with the previous step if it has the same <paramref name="mergeKey"/>).
    /// </summary>
    void EditChannel(Channel channel, int bar, string name, Action change, string? mergeKey = null, TimeSpan? mergeWindow = null);

    /// <summary>Plays a note on the channel's instrument so you hear what you're editing.</summary>
    void PreviewNote(Channel channel, int pitch, int lengthTicks, double velocity);
}
