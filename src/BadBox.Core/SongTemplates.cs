namespace BadBox.Core;

/// <summary>Starting points for a new song.</summary>
public static class SongTemplates
{
    /// <summary>
    /// No notes, but a ready-to-use band: lead, bass, kick, snare and hats with fitting presets,
    /// so you can start drawing straight away instead of setting up instruments first.
    /// </summary>
    public static Song Empty()
    {
        var song = new Song { Name = "Untitled", Tempo = 120, BarCount = 8, LoopLength = 8 };
        song.Channels.AddRange(
        [
            Channel("Lead", "Square Lead", volume: 0.8),
            Channel("Bass", "Triangle Bass", volume: 0.8),
            Channel("Kick", "Kick", volume: 0.8),
            Channel("Snare", "Snare", volume: 0.7, pan: -0.1),
            Channel("Hats", "Closed Hat", volume: 0.6, pan: 0.3),
        ]);
        song.Normalize();
        return song;
    }

    private static Channel Channel(string name, string preset, double volume, double pan = 0) => new()
    {
        Name = name,
        Instrument = BuiltInPresets.Get(preset) ?? new Instrument(),
        Volume = volume,
        Pan = pan,
    };
}
