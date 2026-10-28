using System.Text.Json;
using System.Text.Json.Serialization;
using Themis.Common.Responses;

namespace Themis.Maf;

/// <summary>Pairs the original decision request JSON with its typed inference response.</summary>
/// <param name="Request">The request body supplied by the caller.</param>
/// <param name="Decision">The typed decision response.</param>
public sealed record ThemisDecisionChatResponse(
    [property: JsonPropertyName("request")] JsonElement Request,
    [property: JsonPropertyName("decision")] DecisionResponse Decision);
