namespace Themis.Common.Interfaces;

/// <summary>Abstracts JSON serialization used by the library.</summary>
public interface IJsonWrapper
{
    /// <summary>Serializes a value to JSON.</summary>
    /// <param name="value">Value to serialize.</param>
    /// <returns>The serialized JSON text.</returns>
    string Serialize<T>(T value);

    /// <summary>Deserializes JSON into a value.</summary>
    /// <param name="json">JSON text to deserialize.</param>
    /// <returns>The deserialized value.</returns>
    T Deserialize<T>(string json);
}
