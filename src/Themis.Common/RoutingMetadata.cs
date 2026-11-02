using System.Text.Json.Serialization;
namespace Themis.Common;

/// <summary>Represents RoutingMetadata data exchanged by the library.</summary>
/// <param name="Model">Gets the Model value.</param>
/// <param name="Reason">Gets the Reason value.</param>
/// <param name="Language">Gets the Language value.</param>
/// <param name="Script">Gets the Script value.</param>
/// <param name="Repository">Gets the Repository value.</param>
/// <param name="Workflow">Gets the Workflow value.</param>
/// <param name="ProviderKey">Gets the keyed provider registration used for inference.</param>
public sealed record RoutingMetadata(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("reason")] string Reason,
    [property: JsonPropertyName("language")] string? Language = null,
    [property: JsonPropertyName("script")] string? Script = null,
    [property: JsonPropertyName("repo")] string? Repository = null,
    [property: JsonPropertyName("workflow")] string? Workflow = null,
    [property: JsonPropertyName("providerKey")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ProviderKey = null
);
