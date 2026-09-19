namespace Rldc.Common;

public static class ConfidenceMetrics
{
    public static double Entropy(IEnumerable<double> probabilities) => -probabilities.Where(p => p > 0).Sum(p => p * Math.Log(p));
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
    public static double ProperReward(IReadOnlyList<double> probabilities, IReadOnlyList<bool> outcomes)
    {
        ArgumentNullException.ThrowIfNull(probabilities);
        ArgumentNullException.ThrowIfNull(outcomes);
        if (probabilities.Count == 0 || probabilities.Count != outcomes.Count) throw new ArgumentException("Counts must match and be non-zero.");
        return 1 - probabilities.Zip(outcomes, (p, o) => Math.Pow(p - (o ? 1 : 0), 2)).Average();
    }
}
