using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record WorkflowRequest([property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("input")] string Input, [property: JsonPropertyName("tags")] IReadOnlySet<string>? Tags = null);
