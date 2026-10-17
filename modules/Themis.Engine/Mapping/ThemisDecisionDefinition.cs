using System.Text.Json.Serialization;
using Themis.Common;

namespace Themis.Engine.Mapping;

/// <summary>Describes one persisted decision that can be added to an Engine mapping.</summary>
public sealed record ThemisDecisionDefinition
{
    /// <summary>Creates a persisted decision definition.</summary>
    /// <param name="inputType">Full name of the input type that owns the mapped member.</param>
    /// <param name="mappingKey">Scenario key used to select the mapping.</param>
    /// <param name="decisionKey">Unique decision identifier within the input type and scenario.</param>
    /// <param name="memberName">Input property or field that identifies this decision.</param>
    /// <param name="centralQuestion">Central question evaluated against the request context.</param>
    /// <param name="questions">Question definitions and their declarative answer criteria.</param>
    /// <param name="answerKey">Question key whose typed answer is returned for this decision.</param>
    /// <param name="resolverKey">Optional application-registered request resolver key.</param>
    [JsonConstructor]
    public ThemisDecisionDefinition(
        string inputType,
        string mappingKey,
        string decisionKey,
        string memberName,
        string centralQuestion,
        IReadOnlyDictionary<string, QuestionDefinition> questions,
        string answerKey,
        string? resolverKey = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputType);
        ArgumentException.ThrowIfNullOrWhiteSpace(mappingKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(decisionKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(memberName);
        ArgumentException.ThrowIfNullOrWhiteSpace(centralQuestion);
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentException.ThrowIfNullOrWhiteSpace(answerKey);
        var copiedQuestions = questions.ToDictionary(
            static question => question.Key,
            static question => question.Value,
            StringComparer.Ordinal);
        if (copiedQuestions.Count == 0)
            throw new ArgumentException("At least one question is required.", nameof(questions));
        if (copiedQuestions.Any(static question =>
                string.IsNullOrWhiteSpace(question.Key) || question.Value is null))
        {
            throw new ArgumentException("Question keys and definitions cannot be empty.", nameof(questions));
        }

        var normalizedAnswerKey = answerKey.Trim();
        if (!copiedQuestions.ContainsKey(normalizedAnswerKey))
            throw new ArgumentException($"Question '{normalizedAnswerKey}' is not defined.", nameof(answerKey));
        if (resolverKey is not null && string.IsNullOrWhiteSpace(resolverKey))
            throw new ArgumentException("A resolver key cannot be empty.", nameof(resolverKey));

        InputType = inputType.Trim();
        MappingKey = mappingKey.Trim();
        DecisionKey = decisionKey.Trim();
        MemberName = memberName.Trim();
        CentralQuestion = centralQuestion;
        Questions = copiedQuestions;
        AnswerKey = normalizedAnswerKey;
        ResolverKey = resolverKey?.Trim();
    }

    /// <summary>Gets the full name of the mapped input type.</summary>
    [JsonPropertyName("inputType")]
    public string InputType { get; }

    /// <summary>Gets the scenario key that groups this decision with a mapping.</summary>
    [JsonPropertyName("mappingKey")]
    public string MappingKey { get; }

    /// <summary>Gets the unique decision identifier within the input type and scenario.</summary>
    [JsonPropertyName("decisionKey")]
    public string DecisionKey { get; }

    /// <summary>Gets the input property or field associated with this decision.</summary>
    [JsonPropertyName("memberName")]
    public string MemberName { get; }

    /// <summary>Gets the central question evaluated against the runtime request context.</summary>
    [JsonPropertyName("centralQuestion")]
    public string CentralQuestion { get; }

    /// <summary>Gets the questions and declarative answer criteria.</summary>
    [JsonPropertyName("questions")]
    public IReadOnlyDictionary<string, QuestionDefinition> Questions { get; }

    /// <summary>Gets the question key whose typed answer is returned.</summary>
    [JsonPropertyName("answerKey")]
    public string AnswerKey { get; }

    /// <summary>Gets the optional key of an application-registered request resolver.</summary>
    [JsonPropertyName("resolverKey")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ResolverKey { get; }
}
