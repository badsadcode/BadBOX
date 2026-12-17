using System.Text.Json;
using System.Text.Json.Serialization;

namespace BadBox.Core;

/// <summary>Saves and loads songs as indented JSON (the .badbox format).</summary>
public static class SongSerializer
{
    public const string FileExtension = ".badbox";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static void Save(Song song, Stream stream) => JsonSerializer.Serialize(stream, song, Options);

    public static string ToJson(Song song) => JsonSerializer.Serialize(song, Options);

    public static Song Load(Stream stream) => Finish(JsonSerializer.Deserialize<Song>(stream, Options));

    public static Song FromJson(string json) => Finish(JsonSerializer.Deserialize<Song>(json, Options));

    private static Song Finish(Song? song)
    {
        if (song is null)
            throw new InvalidDataException("The file does not contain a song.");
        if (song.FormatVersion > Song.CurrentFormatVersion)
            throw new InvalidDataException(
                $"This song was saved by a newer version of BadBox (format {song.FormatVersion}).");
        song.Normalize();
        return song;
    }
}
