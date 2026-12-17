using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace BadBox.Core;

/// <summary>Saves and loads songs as indented JSON (the .badbox format), upgrading old files on load.</summary>
public static class SongSerializer
{
    public const string FileExtension = ".badbox";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase), new NoteJsonConverter() },
    };

    public static void Save(Song song, Stream stream) => JsonSerializer.Serialize(stream, song, Options);

    public static string ToJson(Song song) => JsonSerializer.Serialize(song, Options);

    public static Song Load(Stream stream) => FromNode(JsonNode.Parse(stream));

    public static Song FromJson(string json) => FromNode(JsonNode.Parse(json));

    /// <summary>A single instrument as JSON: the user preset format.</summary>
    public static string InstrumentToJson(Instrument instrument) => JsonSerializer.Serialize(instrument, Options);

    public static Instrument InstrumentFromJson(string json)
    {
        var instrument = JsonSerializer.Deserialize<Instrument>(json, Options)
            ?? throw new InvalidDataException("The file does not contain an instrument.");
        instrument.Normalize();
        return instrument;
    }

    private static Song FromNode(JsonNode? node)
    {
        if (node is not JsonObject root)
            throw new InvalidDataException("The file does not contain a song.");

        int version = root["formatVersion"]?.GetValue<int>() ?? 1;
        if (version > Song.CurrentFormatVersion)
            throw new InvalidDataException($"This song was saved by a newer version of BadBox (format {version}).");
        if (version < 2)
            MigrateV1ToV2(root);
        // Versions 2 → 3 → 4 only added fields with neutral defaults: nothing to convert.

        var song = root.Deserialize<Song>(Options) ?? throw new InvalidDataException("The file does not contain a song.");
        song.FormatVersion = Song.CurrentFormatVersion;
        song.Normalize();
        return song;
    }

    /// <summary>
    /// v1 stored note positions in grid steps (stepsPerBeat per beat). v2 uses ticks.
    /// Everything else new in v2 has sensible defaults, except the loop, which should cover the whole song.
    /// </summary>
    private static void MigrateV1ToV2(JsonObject root)
    {
        int stepsPerBeat = root["stepsPerBeat"]?.GetValue<int>() ?? 4;
        if (stepsPerBeat <= 0 || Song.TicksPerBeat % stepsPerBeat != 0)
            throw new InvalidDataException($"Unsupported grid in old song file: {stepsPerBeat} steps per beat.");
        int ticksPerStep = Song.TicksPerBeat / stepsPerBeat;

        foreach (var channel in root["channels"]?.AsArray() ?? [])
            foreach (var pattern in channel?["patterns"]?.AsArray() ?? [])
                foreach (var note in pattern?["notes"]?.AsArray() ?? [])
                {
                    if (note is null)
                        continue;
                    note["start"] = note["start"]!.GetValue<int>() * ticksPerStep;
                    note["length"] = note["length"]!.GetValue<int>() * ticksPerStep;
                }

        root.Remove("stepsPerBeat");
        root["gridPerBeat"] = stepsPerBeat;
        root["loopStart"] = 0;
        root["loopLength"] = root["barCount"]?.GetValue<int>() ?? 8;
        root["formatVersion"] = 2;
    }
}
