using System.Text.Json.Serialization;

namespace Themis.Common.Responses;

/// <summary>Contains typed answers, model usage, and optional routing metadata.</summary>
/// <param name="Answers">Answers keyed by question identifier.</param>
/// <param name="Model">Model identifier that produced the answers.</param>
/// <param name="Usage">Usage measurements for the inference operation.</param>
/// <param name="Routing">Optional metadata describing model selection.</param>
public sealed record DecisionResponse(
    [property: JsonPropertyName("answers")]
    IReadOnlyDictionary<string, DecisionAnswer> Answers,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("usage")] DecisionUsage Usage,
    [property: JsonPropertyName("routing")] RoutingMetadata? Routing = null
);
