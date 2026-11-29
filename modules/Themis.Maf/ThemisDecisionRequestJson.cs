using System.Text.Json;
using System.Text.Json.Serialization;
using Themis.Common;
using Themis.Common.Interfaces;
using Themis.Common.Requests;

namespace Themis.Maf;

/// <summary>Parses a JSON decision request and preserves its original JSON value.</summary>
internal static class ThemisDecisionRequestJson
{
    /// <summary>Deserializes the request using the shared JSON wrapper.</summary>
    /// <param name="json">JSON object representing a decision request.</param>
    /// <param name="jsonWrapper">Shared JSON serializer and deserializer.</param>
    /// <param name="systemMessages">Optional MAF system message text to add to request extras.</param>
    /// <returns>The typed request and its preserved original JSON value.</returns>
    public static ThemisDecisionRequestPayload Deserialize(
        string json,
        IJsonWrapper jsonWrapper,
        IReadOnlyList<string>? systemMessages = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(jsonWrapper);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind is not JsonValueKind.Object)
            throw new JsonException("The decision request must be a JSON object.");

        var request = jsonWrapper.Deserialize<DecisionRequestDto>(json).ToDecisionRequest();
        if (systemMessages is { Count: > 0 })
            request = request with { Extras = AddSystemMessages(request.Extras, systemMessages) };

        return new ThemisDecisionRequestPayload(request, document.RootElement.Clone());
    }

    private static JsonElement AddSystemMessages(
        JsonElement? existingExtras,
        IReadOnlyList<string> systemMessages)
    {
        var mafExtras = default(JsonElement);
        if (existingExtras is { ValueKind: JsonValueKind.Object } extras &&
            extras.TryGetProperty("maf", out var existingMafExtras))
        {
            if (existingMafExtras.ValueKind is not JsonValueKind.Object)
                throw new JsonException("The 'maf' request extras namespace must be a JSON object.");

            mafExtras = existingMafExtras;
        }

        var existingSystemMessages = new List<string>();
        JsonElement existingSystemMessagesElement = default;
        var hasExistingSystemMessages = false;
        if (mafExtras.ValueKind is JsonValueKind.Object)
        {
            foreach (var property in mafExtras.EnumerateObject())
            {
                if (!property.NameEquals("systemMessages"))
                    continue;

                if (hasExistingSystemMessages)
                    throw new JsonException("The 'maf.systemMessages' request extras value must not contain duplicate keys.");

                hasExistingSystemMessages = true;
                existingSystemMessagesElement = property.Value;
            }
        }

        if (hasExistingSystemMessages)
        {
            if (existingSystemMessagesElement.ValueKind is not JsonValueKind.Array)
                throw new JsonException("The 'maf.systemMessages' request extras value must be an array of strings.");

            foreach (var existingMessage in existingSystemMessagesElement.EnumerateArray())
            {
                if (existingMessage.ValueKind is not JsonValueKind.String ||
                    existingMessage.GetString() is not { } existingMessageText)
                {
                    throw new JsonException("The 'maf.systemMessages' request extras value must be an array of strings.");
                }

                existingSystemMessages.Add(existingMessageText);
            }
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            if (existingExtras is { ValueKind: JsonValueKind.Object } requestExtras)
            {
                foreach (var property in requestExtras.EnumerateObject())
                {
                    if (property.NameEquals("maf"))
                        continue;

                    writer.WritePropertyName(property.Name);
                    property.Value.WriteTo(writer);
                }
            }

            writer.WritePropertyName("maf");
            writer.WriteStartObject();
            if (mafExtras.ValueKind is JsonValueKind.Object)
            {
                foreach (var property in mafExtras.EnumerateObject())
                {
                    if (property.NameEquals("systemMessages"))
                        continue;

                    writer.WritePropertyName(property.Name);
                    property.Value.WriteTo(writer);
                }
            }

            writer.WritePropertyName("systemMessages");
            writer.WriteStartArray();
            foreach (var message in existingSystemMessages)
                writer.WriteStringValue(message);
            foreach (var message in systemMessages)
                writer.WriteStringValue(message);
            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        using var mergedExtrasDocument = JsonDocument.Parse(stream.ToArray());
        return mergedExtrasDocument.RootElement.Clone();
    }

    /// <summary>Removes request-owned MAF system messages while preserving the remaining request JSON.</summary>
    /// <param name="request">Original decision request JSON.</param>
    /// <returns>A request value suitable for an untrusted user-message channel.</returns>
    public static JsonElement RemoveMafSystemMessages(JsonElement request)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            if (request.ValueKind is not JsonValueKind.Object)
                throw new JsonException("The decision request must be a JSON object.");

            writer.WriteStartObject();
            foreach (var property in request.EnumerateObject())
            {
                writer.WritePropertyName(property.Name);
                if (!property.NameEquals("extras") ||
                    property.Value.ValueKind is not JsonValueKind.Object)
                {
                    property.Value.WriteTo(writer);
                    continue;
                }

                writer.WriteStartObject();
                foreach (var extra in property.Value.EnumerateObject())
                {
                    writer.WritePropertyName(extra.Name);
                    if (!extra.NameEquals("maf") ||
                        extra.Value.ValueKind is not JsonValueKind.Object)
                    {
                        extra.Value.WriteTo(writer);
                        continue;
                    }

                    writer.WriteStartObject();
                    foreach (var mafProperty in extra.Value.EnumerateObject())
                    {
                        if (mafProperty.NameEquals("systemMessages"))
                            continue;
                        mafProperty.WriteTo(writer);
                    }
                    writer.WriteEndObject();
                }
                writer.WriteEndObject();
            }
            writer.WriteEndObject();
        }

        using var document = JsonDocument.Parse(stream.ToArray());
        return document.RootElement.Clone();
    }

    private sealed record DecisionRequestDto
    {
        [JsonPropertyName("state")]
        public required JsonElement State { get; init; }

        [JsonPropertyName("centralQuestion")]
        public required string CentralQuestion { get; init; }

        [JsonPropertyName("questions")]
        public required IReadOnlyDictionary<string, QuestionDefinition> Questions { get; init; }

        [JsonPropertyName("model")]
        public string? Model { get; init; }

        [JsonPropertyName("task")]
        public string? Task { get; init; }

        [JsonPropertyName("lang")]
        public string? Language { get; init; }

        [JsonPropertyName("extras")]
        public JsonElement? Extras { get; init; }

        public DecisionRequest ToDecisionRequest() =>
            new(State, CentralQuestion, Questions, Model, Task, Language, Extras);
    }
}

/// <summary>Contains a typed decision request and its original JSON representation.</summary>
/// <param name="Request">The typed decision request.</param>
/// <param name="OriginalJson">The original request JSON value.</param>
internal readonly record struct ThemisDecisionRequestPayload(
    DecisionRequest Request,
    JsonElement OriginalJson);
