using System.Text.Json.Serialization;
namespace Rldc.Common;

/// <summary>Represents WorkflowResponse data exchanged by the library.</summary>
/// <param name="Workflow">Gets the Workflow value.</param>
/// <param name="Output">Gets the Output value.</param>
public sealed record WorkflowResponse(
    [property: JsonPropertyName("workflow")] string Workflow,
    [property: JsonPropertyName("output")] string Output
);
