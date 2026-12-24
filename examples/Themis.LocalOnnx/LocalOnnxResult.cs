using System.Globalization;

namespace Themis.LocalOnnx;

/// <summary>Represents the sample's typed Choice, Score, and Noul decision.</summary>
/// <param name="Choice">Selected customer-contact route.</param>
/// <param name="ChoiceConfidence">Confidence in the selected route.</param>
/// <param name="ScoreLabel">Selected response-priority label.</param>
/// <param name="Score">Selected response-priority index.</param>
/// <param name="ScoreConfidence">Confidence in the selected score.</param>
/// <param name="CallbackRequired">Whether the model indicates a callback is required.</param>
/// <param name="CallbackProbability">Probability of the callback outcome.</param>
/// <param name="CallbackConfidence">Confidence in the callback outcome.</param>
public sealed record LocalOnnxResult(
    string Choice,
    double ChoiceConfidence,
    string ScoreLabel,
    double Score,
    double ScoreConfidence,
    bool CallbackRequired,
    double CallbackProbability,
    double CallbackConfidence)
{
    /// <summary>Formats a result with invariant, stable labels and three decimal places.</summary>
    /// <returns>Three display lines, one for each typed answer.</returns>
    public string Format()
    {
        FormattableString choice = $"Choice: {Choice} (confidence {ChoiceConfidence:F3})";
        FormattableString score = $"Score: {ScoreLabel} (index {Score:F0}, confidence {ScoreConfidence:F3})";
        FormattableString noul = $"Noul: {CallbackRequired.ToString().ToLowerInvariant()} (probability {CallbackProbability:F3}, confidence {CallbackConfidence:F3})";

        return string.Join(
            Environment.NewLine,
            choice.ToString(CultureInfo.InvariantCulture),
            score.ToString(CultureInfo.InvariantCulture),
            noul.ToString(CultureInfo.InvariantCulture));
    }
}
