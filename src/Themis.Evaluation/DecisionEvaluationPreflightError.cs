using System.Text.Json.Serialization;

namespace Themis.Evaluation;

/// <summary>Describes one dataset line that failed preflight validation.</summary>
/// <param name="LineNumber">One-based line number in the dataset.</param>
/// <param name="Message">Sanitized validation error summary.</param>
public sealed record DecisionEvaluationPreflightError(
    [property: JsonPropertyName("lineNumber")] int LineNumber,
    [property: JsonPropertyName("message")] string Message);
