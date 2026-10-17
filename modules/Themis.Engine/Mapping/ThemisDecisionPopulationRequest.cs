using System.Text.Json;
using System.Text.Json.Serialization;

namespace Themis.Engine.Mapping;

/// <summary>Provides application context to a decision-definition population provider.</summary>
public sealed record ThemisDecisionPopulationRequest
{
    /// <summary>Creates a decision-definition population request.</summary>
    /// <param name="inputType">Full name of the input type for which definitions are generated.</param>
    /// <param name="mappingKey">Scenario key receiving generated definitions.</param>
    /// <param name="context">Application-supplied context used to propose decisions.</param>
    public ThemisDecisionPopulationRequest(string inputType, string mappingKey, JsonElement context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputType);
        ArgumentException.ThrowIfNullOrWhiteSpace(mappingKey);
        if (context.ValueKind is JsonValueKind.Undefined)
            throw new ArgumentException("Population context must contain a JSON value.", nameof(context));

        InputType = inputType.Trim();
        MappingKey = mappingKey.Trim();
        Context = context.Clone();
    }

    /// <summary>Gets the full name of the input type for which definitions are generated.</summary>
    [JsonPropertyName("inputType")]
    public string InputType { get; }

    /// <summary>Gets the scenario key receiving generated definitions.</summary>
    [JsonPropertyName("mappingKey")]
    public string MappingKey { get; }

    /// <summary>Gets the application-supplied context used to propose decisions.</summary>
    [JsonPropertyName("context")]
    public JsonElement Context { get; }
}
