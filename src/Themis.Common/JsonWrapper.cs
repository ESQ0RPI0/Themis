using Themis.Common.Interfaces;
using System.Text.Json;

namespace Themis.Common;

/// <summary>Serializes and deserializes values using the shared JSON settings.</summary>
internal sealed class JsonWrapper : IJsonWrapper
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    /// <summary>Serializes a value to indented JSON.</summary>
    /// <param name="value">Value to serialize.</param>
    /// <returns>The serialized JSON text.</returns>
    public string Serialize<T>(T value)
    {
        return JsonSerializer.Serialize(value ?? throw new ArgumentNullException(nameof(value)), Options);
    }

    /// <summary>Deserializes JSON into a value.</summary>
    /// <param name="json">JSON text to deserialize.</param>
    /// <returns>The deserialized value.</returns>
    public T Deserialize<T>(string json)
    {
        return JsonSerializer.Deserialize<T>(json ?? throw new ArgumentNullException(nameof(json)), Options)
            ?? throw new JsonException();
    }
}
