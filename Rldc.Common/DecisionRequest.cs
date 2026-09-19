using System.Text.Json;
using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record DecisionRequest { public DecisionRequest(JsonElement state, IReadOnlyDictionary<string, QuestionDefinition> questions, string? model=null, string? task=null, string? lang=null) { ArgumentNullException.ThrowIfNull(questions); State=state; Questions=questions; Model=model; Task=task; Language=lang; } [JsonPropertyName("state")] public JsonElement State { get; init; } [JsonPropertyName("questions")] public IReadOnlyDictionary<string, QuestionDefinition> Questions { get; init; } [JsonPropertyName("model")] public string? Model { get; init; } [JsonPropertyName("task")] public string? Task { get; init; } [JsonPropertyName("lang")] public string? Language { get; init; } }
