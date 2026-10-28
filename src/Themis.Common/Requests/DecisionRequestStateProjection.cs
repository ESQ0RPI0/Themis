using System.Text;
using System.Text.Json;

namespace Themis.Common.Requests;

/// <summary>Projects a decision request's state and extras into model-facing JSON.</summary>
public static class DecisionRequestStateProjection
{
    /// <summary>Returns the legacy state shape when possible, otherwise a state-and-extras envelope.</summary>
    /// <param name="request">Decision request to project.</param>
    /// <returns>JSON text representing the state context sent to a model.</returns>
    public static string ToModelInputJson(DecisionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Extras is not { ValueKind: JsonValueKind.Object } extras ||
            !extras.EnumerateObject().Any())
        {
            return request.State.ToString();
        }

        if (TryGetLegacyCurrentResults(extras, out var currentResults))
            return WriteLegacyState(request.State, currentResults);

        return WriteStateAndExtras(request.State, extras);
    }

    private static bool TryGetLegacyCurrentResults(JsonElement extras, out JsonElement currentResults)
    {
        currentResults = default;
        var properties = extras.EnumerateObject().ToArray();
        if (properties.Length != 1 ||
            !properties[0].NameEquals("rldc") ||
            properties[0].Value.ValueKind is not JsonValueKind.Object)
        {
            return false;
        }

        var themisProperties = properties[0].Value.EnumerateObject().ToArray();
        if (themisProperties.Length != 1 || !themisProperties[0].NameEquals("currentResults"))
            return false;

        currentResults = themisProperties[0].Value;
        return true;
    }

    private static string WriteLegacyState(JsonElement state, JsonElement currentResults)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("state");
            state.WriteTo(writer);
            writer.WritePropertyName("currentResults");
            currentResults.WriteTo(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string WriteStateAndExtras(JsonElement state, JsonElement extras)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("state");
            state.WriteTo(writer);
            writer.WritePropertyName("extras");
            extras.WriteTo(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
