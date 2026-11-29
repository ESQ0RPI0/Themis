using System.Text.Json;
using System.Text.Json.Serialization;

namespace Themis.Common.Requests;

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
    /// <param name="extras">Optional namespaced context separate from the application state.</param>
    public DecisionRequest(
        JsonElement state,
        string centralQuestion,
        IReadOnlyDictionary<string, QuestionDefinition> questions,
        string? model = null,
        string? task = null,
        string? lang = null,
        JsonElement? extras = null)
    {
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentException.ThrowIfNullOrWhiteSpace(centralQuestion);
        ValidateExtras(extras);
        State = state;
        CentralQuestion = centralQuestion;
        Questions = questions;
        Model = model;
        Task = task;
        Language = lang;
        Extras = extras;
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

    /// <summary>Gets optional namespaced model context that is separate from the application state.</summary>
    [JsonPropertyName("extras")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Extras { get; init; }

    /// <summary>Validates provider-neutral request values replaced after construction.</summary>
    /// <exception cref="ArgumentException">The state, central question, or questions are invalid.</exception>
    /// <exception cref="InvalidDataException">The extras namespace is invalid.</exception>
    public void ValidateEnvelope()
    {
        if (State.ValueKind is JsonValueKind.Undefined)
            throw new ArgumentException("The decision request state must be a JSON value.", nameof(State));
        ArgumentException.ThrowIfNullOrWhiteSpace(CentralQuestion, nameof(CentralQuestion));
        ArgumentNullException.ThrowIfNull(Questions, nameof(Questions));
        if (Questions.Count == 0)
            throw new ArgumentException("The decision request must contain at least one question.", nameof(Questions));
        ValidateExtras(Extras);
        foreach (var (questionId, question) in Questions)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(questionId);
            ArgumentNullException.ThrowIfNull(question);
            question.Validate();
        }
    }

    /// <summary>Validates the complete canonical request, including values replaced after construction.</summary>
    /// <exception cref="ArgumentException">The state, central question, or questions are invalid.</exception>
    /// <exception cref="InvalidDataException">A question definition or extras namespace is invalid.</exception>
    public void Validate()
    {
        ValidateEnvelope();
        _ = DecisionQuestionPreparer.PrepareQuestions(this);
    }

    private static void ValidateExtras(JsonElement? extras)
    {
        if (extras is null || extras.Value.ValueKind is JsonValueKind.Null)
            return;

        var extrasObject = extras.Value;
        if (extrasObject.ValueKind is not JsonValueKind.Object)
        {
            throw new ArgumentException("Decision request extras must be a JSON object or null.", nameof(extras));
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in extrasObject.EnumerateObject())
        {
            if (!names.Add(property.Name))
                throw new ArgumentException($"Decision request extras contain duplicate key '{property.Name}'.", nameof(extras));

            if (!property.NameEquals("themis"))
                continue;

            if (property.Value.ValueKind is not JsonValueKind.Object)
                throw new ArgumentException("The reserved 'themis' extras namespace must be a JSON object.", nameof(extras));

            var themisNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var themisProperty in property.Value.EnumerateObject())
            {
                if (!themisNames.Add(themisProperty.Name))
                    throw new ArgumentException(
                        $"The reserved 'themis' extras namespace contains duplicate key '{themisProperty.Name}'.",
                        nameof(extras));
            }
        }
    }
}
