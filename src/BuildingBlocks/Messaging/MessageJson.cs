using System.Text.Json;
using System.Text.Json.Serialization;

namespace BuildingBlocks.Messaging;

/// <summary>One shared JSON format for every message on the bus (camelCase, enums as strings).</summary>
public static class MessageJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Serialize<T>(T message) => JsonSerializer.Serialize(message, Options);

    public static T Deserialize<T>(ReadOnlyMemory<byte> body) =>
        JsonSerializer.Deserialize<T>(body.Span, Options)
        ?? throw new JsonException($"Message body could not be read as {typeof(T).Name}.");
}
