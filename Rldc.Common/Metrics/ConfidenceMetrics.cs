namespace Rldc.Common;

/// <summary>Calculates confidence and calibration metrics.</summary>
public static class ConfidenceMetrics
{
    /// <summary>Calculates Shannon entropy for positive probabilities.</summary>
    /// <param name="probabilities">Probability values to evaluate.</param>
    /// <returns>The entropy value.</returns>
    public static double Entropy(IEnumerable<double> probabilities)
    {
        return -probabilities.Where(p => p > 0).Sum(p => p * Math.Log(p));
    }

    /// <summary>Calculates expected calibration error across confidence bins.</summary>
    /// <param name="confidences">Predicted confidence values.</param>
    /// <param name="outcomes">Observed outcome values.</param>
    /// <param name="bins">Number of calibration bins.</param>
    /// <returns>The expected calibration error.</returns>
    public static double ExpectedCalibrationError(IReadOnlyList<double> confidences, IReadOnlyList<bool> outcomes, int bins = 10)
    {
        ArgumentNullException.ThrowIfNull(confidences);
        ArgumentNullException.ThrowIfNull(outcomes);
        if (confidences.Count == 0 || confidences.Count != outcomes.Count) throw new ArgumentException("Counts must match and be non-zero.");
        return Enumerable.Range(0, bins).Sum(bin =>
        {
            var indexes = Enumerable.Range(0, confidences.Count).Where(i => Math.Min((int)(confidences[i] * bins), bins - 1) == bin).ToArray();
            return indexes.Length == 0 ? 0 : indexes.Length / (double)confidences.Count * Math.Abs(indexes.Average(i => confidences[i]) - indexes.Average(i => outcomes[i] ? 1 : 0));
        });
    }
    /// <summary>Calculates a squared-error proper reward.</summary>
    /// <param name="probabilities">Predicted probability values.</param>
    /// <param name="outcomes">Observed outcome values.</param>
    /// <returns>The proper reward.</returns>
    public static double ProperReward(IReadOnlyList<double> probabilities, IReadOnlyList<bool> outcomes)
    {
        ArgumentNullException.ThrowIfNull(probabilities);
        ArgumentNullException.ThrowIfNull(outcomes);
        if (probabilities.Count == 0 || probabilities.Count != outcomes.Count) throw new ArgumentException("Counts must match and be non-zero.");
        return 1 - probabilities.Zip(outcomes, (p, o) => Math.Pow(p - (o ? 1 : 0), 2)).Average();
    }
}
