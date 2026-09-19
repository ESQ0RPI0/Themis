using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record RoutingMetadata([property: JsonPropertyName("model")] string Model,[property: JsonPropertyName("reason")] string Reason,[property: JsonPropertyName("language")] string? Language=null,[property: JsonPropertyName("script")] string? Script=null,[property: JsonPropertyName("repo")] string? Repository=null,[property: JsonPropertyName("workflow")] string? Workflow=null);
