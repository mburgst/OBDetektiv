using System.Text.Json;

namespace OBDetektiv.Core;

// Callers still validate size, schema, keys and time provenance for their format.
// Keep the original serializer settings and the format-specific error message.
internal static class RequiredJson
{
    internal static T DeserializeRequired<T>(this JsonElement element, JsonSerializerOptions options,
        string emptyMessage) where T : class =>
        element.Deserialize<T>(options) ?? throw new InvalidDataException(emptyMessage);
}
