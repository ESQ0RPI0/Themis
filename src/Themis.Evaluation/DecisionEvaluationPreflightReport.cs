using System.Text.Json.Serialization;

namespace Themis.Evaluation;

/// <summary>Privacy-safe aggregate findings from evaluation dataset preflight.</summary>
/// <param name="TotalCaseCount">Number of non-empty JSONL records inspected.</param>
/// <param name="ValidCaseCount">Number of records that passed evaluation-case validation.</param>
/// <param name="InvalidCaseCount">Number of records that failed validation.</param>
/// <param name="Errors">Sanitized errors with source line numbers.</param>
/// <param name="QuestionKinds">Question-kind occurrence counts.</param>
/// <param name="MissingRequiredValues">Missing or empty required-value counts.</param>
/// <param name="Questions">Per-question kind and anonymized class frequencies.</param>
public sealed record DecisionEvaluationPreflightReport(
    [property: JsonPropertyName("totalCaseCount")] int TotalCaseCount,
    [property: JsonPropertyName("validCaseCount")] int ValidCaseCount,
    [property: JsonPropertyName("invalidCaseCount")] int InvalidCaseCount,
    [property: JsonPropertyName("errors")] IReadOnlyList<DecisionEvaluationPreflightError> Errors,
    [property: JsonPropertyName("questionKinds")] IReadOnlyDictionary<string, int> QuestionKinds,
    [property: JsonPropertyName("missingRequiredValues")] IReadOnlyDictionary<string, int> MissingRequiredValues,
    [property: JsonPropertyName("questions")] IReadOnlyList<DecisionEvaluationPreflightQuestion> Questions);
