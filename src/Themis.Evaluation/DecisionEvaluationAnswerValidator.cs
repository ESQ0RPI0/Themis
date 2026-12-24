using Themis.Common;
using Themis.Common.Answers;

namespace Themis.Evaluation;

/// <summary>Validates confirmed evaluation answers and their probability payloads.</summary>
internal static class DecisionEvaluationAnswerValidator
{
    /// <summary>Determines whether an answer contains a usable decision value and valid probabilities.</summary>
    /// <param name="answer">Confirmed answer to validate.</param>
    /// <returns><see langword="true"/> when the answer is valid for evaluation; otherwise, <see langword="false"/>.</returns>
    internal static bool IsValid(DecisionAnswer answer) =>
        answer switch
        {
            ChoiceAnswer choice =>
                !string.IsNullOrWhiteSpace(choice.Choice) &&
                IsValidProbability(choice.Confidence) &&
                choice.Probabilities is not null &&
                IsValidDistribution(choice.Probabilities) &&
                choice.Probabilities.ContainsKey(choice.Choice),
            ScoreAnswer score =>
                double.IsFinite(score.Score) &&
                score.Score >= 0 &&
                score.Legend is not null &&
                score.Score < score.Legend.Count &&
                score.Score == Math.Truncate(score.Score) &&
                double.IsFinite(score.ExpectedScore) &&
                IsValidProbability(score.Confidence) &&
                score.Probabilities is not null &&
                IsValidDistribution(score.Probabilities),
            NoulAnswer noul =>
                IsValidProbability(noul.Noul) &&
                IsValidProbability(noul.Probability) &&
                IsValidProbability(noul.Confidence),
            _ => false
        };

    /// <summary>Determines whether a non-empty probability distribution sums to one.</summary>
    /// <param name="probabilities">Probability values to validate.</param>
    /// <returns><see langword="true"/> when all values are valid and sum to one.</returns>
    internal static bool IsValidDistribution(IReadOnlyDictionary<string, double> probabilities) =>
        probabilities.Count > 0 &&
        probabilities.Values.All(IsValidProbability) &&
        Math.Abs(probabilities.Values.Sum() - 1) <= 1e-6;

    /// <summary>Determines whether a value is a finite probability.</summary>
    /// <param name="probability">Value to validate.</param>
    /// <returns><see langword="true"/> when the value is between zero and one.</returns>
    internal static bool IsValidProbability(double probability) =>
        double.IsFinite(probability) && probability is >= 0 and <= 1;
}
