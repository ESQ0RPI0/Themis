using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record WorkflowResponse([property: JsonPropertyName("workflow")] string Workflow, [property: JsonPropertyName("output")] string Output);
