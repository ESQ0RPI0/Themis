using System.Text.Json;
using Themis.Common.Interfaces;

/// <summary>Creates owned JSON elements through Themis's serialization abstraction.</summary>
internal static class JsonElementFactory
{
    /// <summary>Serializes a value and returns a detached JSON element.</summary>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="jsonWrapper">Serializer abstraction used by Themis.</param>
    /// <param name="value">Value to serialize.</param>
    /// <returns>A cloned JSON element that remains valid after parsing completes.</returns>
    internal static JsonElement Create<TValue>(IJsonWrapper jsonWrapper, TValue value)
    {
        ArgumentNullException.ThrowIfNull(jsonWrapper);
        using var document = JsonDocument.Parse(jsonWrapper.Serialize(value));
        return document.RootElement.Clone();
    }
}
