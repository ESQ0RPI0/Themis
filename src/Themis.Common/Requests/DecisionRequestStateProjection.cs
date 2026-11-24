using System.Text;
using System.Text.Json;

namespace Themis.Common.Requests;

/// <summary>Projects a decision request's state and extras into model-facing JSON.</summary>
public static class DecisionRequestStateProjection
{
    /// <summary>Returns raw state when extras are absent, otherwise a state-and-extras envelope.</summary>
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

        return WriteStateAndExtras(request.State, extras);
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
