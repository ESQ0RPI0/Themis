using System.Text.Json.Serialization;
namespace Rldc.Common.Requests;

/// <summary>Represents WorkflowRequest data exchanged by the library.</summary>
/// <param name="Name">Gets the Name value.</param>
/// <param name="Input">Gets the Input value.</param>
/// <param name="Tags">Gets the Tags value.</param>
public sealed record WorkflowRequest(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("input")] string Input,
    [property: JsonPropertyName("tags")] IReadOnlySet<string>? Tags = null
);
