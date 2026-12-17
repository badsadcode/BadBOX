namespace BadBox.App.ViewModels;

/// <summary>What a channel row needs from the main view model (which owns the song and the undo history).</summary>
public interface IChannelHost
{
    void DuplicateChannel(ChannelRowViewModel row);
    void DeleteChannel(ChannelRowViewModel row);

    /// <summary>Mute, solo or name changed: not undoable, but the audio thread and titles need to know.</summary>
    void ChannelSettingsChanged(ChannelRowViewModel row);

    void SelectCell(SequenceCellViewModel cell);
}
