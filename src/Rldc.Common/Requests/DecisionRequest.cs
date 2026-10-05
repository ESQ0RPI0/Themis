using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rldc.Common.Requests;

/// <summary>Describes state and questions for a decision inference request.</summary>
public sealed record DecisionRequest
{
    /// <summary>Creates a decision request.</summary>
    /// <param name="state">State supplied to the decision model.</param>
    /// <param name="centralQuestion">Central question evaluated against the state.</param>
    /// <param name="questions">Questions to answer.</param>
    /// <param name="model">Optional model identifier.</param>
    /// <param name="task">Optional task identifier.</param>
    /// <param name="lang">Optional language hint.</param>
    public DecisionRequest(
        JsonElement state,
        string centralQuestion,
        IReadOnlyDictionary<string, QuestionDefinition> questions,
        string? model = null,
        string? task = null,
        string? lang = null)
    {
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentException.ThrowIfNullOrWhiteSpace(centralQuestion);
        State = state;
        CentralQuestion = centralQuestion;
        Questions = questions;
        Model = model;
        Task = task;
        Language = lang;
    }

    /// <summary>Gets the state supplied to the model.</summary>
    [JsonPropertyName("state")]
    public JsonElement State { get; init; }

    /// <summary>Gets the central question evaluated against the state.</summary>
    [JsonPropertyName("centralQuestion")]
    public string CentralQuestion { get; init; }

    /// <summary>Gets the questions to answer.</summary>
    [JsonPropertyName("questions")]
    public IReadOnlyDictionary<string, QuestionDefinition> Questions { get; init; }

    /// <summary>Gets the optional model identifier.</summary>
    [JsonPropertyName("model")]
    public string? Model { get; init; }

    /// <summary>Gets the optional task identifier.</summary>
    [JsonPropertyName("task")]
    public string? Task { get; init; }

    /// <summary>Gets the optional language hint.</summary>
    [JsonPropertyName("lang")]
    public string? Language { get; init; }
}
