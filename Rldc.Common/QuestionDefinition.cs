using System.Text.Json;
using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record QuestionDefinition { public QuestionDefinition(QuestionType type, string instructions, JsonElement criteria = default) { ArgumentException.ThrowIfNullOrWhiteSpace(instructions); Type=type; Instructions=instructions; Criteria=criteria; } [JsonPropertyName("type")] public QuestionType Type { get; init; } [JsonPropertyName("instructions")] public string Instructions { get; init; } [JsonPropertyName("criteria")] public JsonElement Criteria { get; init; } }
