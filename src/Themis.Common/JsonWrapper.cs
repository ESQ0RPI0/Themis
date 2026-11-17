using System.Text.Json;
using Themis.Common.Interfaces;

namespace Themis.Common;

/// <summary>Serializes and deserializes values using the shared JSON settings.</summary>
internal sealed class JsonWrapper : IJsonWrapper
{
    private static readonly IReadOnlyDictionary<JsonSerializerDefaults, JsonWrapper> Defaults =
        new Dictionary<JsonSerializerDefaults, JsonWrapper>
        {
            [JsonSerializerDefaults.General] = new(JsonSerializerDefaults.General),
            [JsonSerializerDefaults.Web] = new(JsonSerializerDefaults.Web)
        };

    private readonly JsonSerializerOptions _options;

    /// <summary>Creates the indented web-default serializer used by dependency injection.</summary>
    public JsonWrapper() =>
        _options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };

    private JsonWrapper(JsonSerializerDefaults defaults) =>
        _options = new JsonSerializerOptions(defaults);

    /// <summary>Gets the shared compact serializer for the requested framework defaults.</summary>
    /// <param name="defaults">Framework-provided serializer defaults to use.</param>
    /// <returns>The shared serializer wrapper for those defaults.</returns>
    internal static JsonWrapper ForDefaults(JsonSerializerDefaults defaults) =>
        Defaults.TryGetValue(defaults, out var wrapper)
            ? wrapper
            : throw new ArgumentOutOfRangeException(nameof(defaults), defaults, "Unsupported JSON serializer defaults.");

    /// <summary>Serializes a value using this wrapper's configured options.</summary>
    /// <param name="value">Value to serialize.</param>
    /// <returns>The serialized JSON text.</returns>
    public string Serialize<T>(T value)
    {
        return JsonSerializer.Serialize(value ?? throw new ArgumentNullException(nameof(value)), _options);
    }

    /// <summary>Deserializes JSON into a value.</summary>
    /// <param name="json">JSON text to deserialize.</param>
    /// <returns>The deserialized value.</returns>
    public T Deserialize<T>(string json)
    {
        return JsonSerializer.Deserialize<T>(json ?? throw new ArgumentNullException(nameof(json)), _options)
            ?? throw new JsonException();
    }
}
