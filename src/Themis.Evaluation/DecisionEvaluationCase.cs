using System.Text.Json;
using System.Text.Json.Serialization;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Interfaces;
using Themis.Common.Requests;

namespace Themis.Evaluation;

/// <summary>One versioned, confirmed decision example for offline evaluation.</summary>
public sealed record DecisionEvaluationCase
{
    /// <summary>Creates a version 1 case from an application-owned state object.</summary>
    /// <typeparam name="TState">Application state type.</typeparam>
    /// <param name="state">State serialized by Themis for evaluation.</param>
    /// <param name="centralQuestion">Central decision question.</param>
    /// <param name="questions">Question definitions used for inference.</param>
    /// <param name="confirmedAnswers">Confirmed answer for each question.</param>
    /// <param name="metadata">Optional case metadata.</param>
    /// <param name="task">Optional task identifier forwarded to inference.</param>
    /// <param name="language">Optional language hint forwarded to inference.</param>
    /// <param name="extras">Optional namespaced context forwarded to inference.</param>
    /// <param name="jsonWrapper">Optional serializer for state, extras, and metadata.</param>
    /// <param name="jsonSerializerDefaults">Defaults used when no custom JSON wrapper is supplied.</param>
    /// <returns>A validated case ready for evaluation.</returns>
    public static DecisionEvaluationCase Create<TState>(
        TState state,
        string centralQuestion,
        IReadOnlyDictionary<string, QuestionDefinition> questions,
        IReadOnlyDictionary<string, DecisionAnswer> confirmedAnswers,
        object? metadata = null,
        string? task = null,
        string? language = null,
        object? extras = null,
        IJsonWrapper? jsonWrapper = null,
        JsonSerializerDefaults jsonSerializerDefaults = JsonSerializerDefaults.Web)
    {
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentNullException.ThrowIfNull(confirmedAnswers);
        var json = jsonWrapper ?? JsonWrapper.ForDefaults(jsonSerializerDefaults);
        using var document = JsonDocument.Parse(json.Serialize(state));
        JsonElement? metadataElement = metadata is null
            ? null
            : SerializeToElement(json, metadata);
        JsonElement? extrasElement = extras is null
            ? null
            : SerializeToElement(json, extras);
        var evaluationCase = new DecisionEvaluationCase
        {
            Version = 1,
            State = document.RootElement.Clone(),
            CentralQuestion = centralQuestion,
            Questions = questions,
            ConfirmedAnswers = confirmedAnswers,
            Metadata = metadataElement,
            Task = task,
            Language = language,
            Extras = extrasElement
        };
        evaluationCase.Validate();
        return evaluationCase;
    }

    private static JsonElement SerializeToElement<TValue>(IJsonWrapper json, TValue value)
    {
        using var document = JsonDocument.Parse(json.Serialize(value));
        return document.RootElement.Clone();
    }

    /// <summary>Gets the JSONL schema version, currently 1.</summary>
    [JsonPropertyName("version")]
    public required int Version { get; init; }

    /// <summary>Gets the input state for inference.</summary>
    [JsonPropertyName("state")]
    public JsonElement State { get; init; }

    /// <summary>Gets the central decision question.</summary>
    [JsonPropertyName("centralQuestion")]
    public required string CentralQuestion { get; init; }

    /// <summary>Gets the question definitions used for inference.</summary>
    [JsonPropertyName("questions")]
    public required IReadOnlyDictionary<string, QuestionDefinition> Questions { get; init; }

    /// <summary>Gets the confirmed answer for each question.</summary>
    [JsonPropertyName("confirmedAnswers")]
    public required IReadOnlyDictionary<string, DecisionAnswer> ConfirmedAnswers { get; init; }

    /// <summary>Gets optional case metadata.</summary>
    [JsonPropertyName("metadata")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Metadata { get; init; }

    /// <summary>Gets the optional task identifier forwarded to inference.</summary>
    [JsonPropertyName("task")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Task { get; init; }

    /// <summary>Gets the optional language hint forwarded to inference.</summary>
    [JsonPropertyName("lang")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Language { get; init; }

    /// <summary>Gets optional namespaced context forwarded to inference.</summary>
    [JsonPropertyName("extras")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Extras { get; init; }

    /// <summary>Validates required labels and version before evaluation.</summary>
    public void Validate()
    {
        if (Version != 1)
            throw new InvalidDataException($"Unsupported evaluation case version '{Version}'.");
        ArgumentException.ThrowIfNullOrWhiteSpace(CentralQuestion);
        ArgumentNullException.ThrowIfNull(Questions);
        ArgumentNullException.ThrowIfNull(ConfirmedAnswers);
        if (Questions.Count == 0)
            throw new InvalidDataException("An evaluation case must define at least one question.");
        if (State.ValueKind is JsonValueKind.Undefined)
            throw new InvalidDataException("An evaluation case must define a JSON state value.");
        if (Questions.Count != ConfirmedAnswers.Count)
            throw new InvalidDataException("Evaluation questions and confirmed answers must have the same keys.");
        foreach (var questionId in Questions.Keys)
        {
            if (!ConfirmedAnswers.ContainsKey(questionId))
                throw new InvalidDataException(
                    $"Evaluation case is missing the confirmed answer for question '{questionId}'.");
            var question = Questions[questionId]
                ?? throw new InvalidDataException(
                    $"Evaluation case contains a null definition for question '{questionId}'.");
            var answer = ConfirmedAnswers[questionId];
            var validAnswerType = question.Type switch
            {
                QuestionType.Choice => answer is ChoiceAnswer,
                QuestionType.Score => answer is ScoreAnswer,
                QuestionType.Noul => answer is NoulAnswer,
                _ => false
            };
            if (!validAnswerType)
                throw new InvalidDataException(
                    $"Confirmed answer for question '{questionId}' does not match its declared answer type.");
        }

        try
        {
            _ = new DecisionRequest(
                State,
                CentralQuestion,
                Questions,
                task: Task,
                lang: Language,
                extras: Extras);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("Evaluation case contains an invalid decision request.", exception);
        }
    }
}
