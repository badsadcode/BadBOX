using System.Text.Json;
using System.Text.Json.Serialization;

namespace BadBox.Core;

/// <summary>
/// Reads and writes notes as <c>{ "pitch", "start", "length", "velocity" }</c>.
/// </summary>
/// <remarks>
/// Why a custom converter: System.Text.Json fills a missing constructor value with 0, not the parameter's
/// default, so notes saved before velocity existed would load silent. Here a missing velocity means 1.
/// Velocity 1 is also left out when writing, which keeps files compact (most notes are at full velocity).
/// </remarks>
public sealed class NoteJsonConverter : JsonConverter<Note>
{
    public override Note Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("Expected a note object.");

        int pitch = 60, start = 0, length = 1;
        double velocity = 1;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            string name = reader.GetString()!;
            reader.Read();
            switch (name.ToLowerInvariant())
            {
                case "pitch": pitch = reader.GetInt32(); break;
                case "start": start = reader.GetInt32(); break;
                case "length": length = reader.GetInt32(); break;
                case "velocity": velocity = reader.GetDouble(); break;
                default: reader.Skip(); break;
            }
        }
        return new Note(pitch, Math.Max(0, start), Math.Max(1, length), Math.Clamp(velocity, 0, 1));
    }

    public override void Write(Utf8JsonWriter writer, Note note, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteNumber("pitch", note.Pitch);
        writer.WriteNumber("start", note.Start);
        writer.WriteNumber("length", note.Length);
        if (note.Velocity != 1)
            writer.WriteNumber("velocity", Math.Round(note.Velocity, 3));
        writer.WriteEndObject();
    }
}
