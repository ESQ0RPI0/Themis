using System.Text.Json.Serialization;

namespace Themis.Evaluation;

/// <summary>Aggregates question kinds and anonymized confirmed class frequencies.</summary>
/// <param name="QuestionId">Anonymous stable question identifier.</param>
/// <param name="QuestionKinds">Question-kind occurrence counts.</param>
/// <param name="ClassFrequencies">Anonymized class occurrence counts.</param>
public sealed record DecisionEvaluationPreflightQuestion(
    [property: JsonPropertyName("questionId")] string QuestionId,
    [property: JsonPropertyName("questionKinds")] IReadOnlyDictionary<string, int> QuestionKinds,
    [property: JsonPropertyName("classFrequencies")] IReadOnlyDictionary<string, int> ClassFrequencies);
