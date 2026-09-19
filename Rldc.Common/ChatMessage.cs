using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record ChatMessage([property: JsonPropertyName("role")] string Role, [property: JsonPropertyName("content")] string Content);
