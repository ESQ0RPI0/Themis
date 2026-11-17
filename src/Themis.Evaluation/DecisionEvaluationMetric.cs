using System.Text.Json.Serialization;

namespace Themis.Evaluation;

/// <summary>Aggregated confirmed-answer and confidence metrics for one question.</summary>
public sealed record DecisionEvaluationMetric(
    [property: JsonPropertyName("questionId")] string QuestionId,
    [property: JsonPropertyName("answerKind")] string AnswerKind,
    [property: JsonPropertyName("count")] int Count,
    [property: JsonPropertyName("correct")] int Correct,
    [property: JsonPropertyName("accuracy")] double Accuracy,
    [property: JsonPropertyName("brierScore")] double? BrierScore,
    [property: JsonPropertyName("expectedCalibrationError")] double? ExpectedCalibrationError,
    [property: JsonPropertyName("confusionCounts")] IReadOnlyDictionary<string, int> ConfusionCounts);
