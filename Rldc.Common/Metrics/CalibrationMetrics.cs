using System.Text.Json.Serialization;
namespace Rldc.Common.Metrics;

/// <summary>Represents CalibrationMetrics data exchanged by the library.</summary>
/// <param name="Confidence">Gets the Confidence value.</param>
/// <param name="Accuracy">Gets the Accuracy value.</param>
/// <param name="Entropy">Gets the Entropy value.</param>
/// <param name="ExpectedCalibrationError">Gets the ExpectedCalibrationError value.</param>
/// <param name="ProperReward">Gets the ProperReward value.</param>
public sealed record CalibrationMetrics(
    [property: JsonPropertyName("confidence")] double Confidence,
    [property: JsonPropertyName("accuracy")] double Accuracy,
    [property: JsonPropertyName("entropy")] double Entropy,
    [property: JsonPropertyName("expectedCalibrationError")] double ExpectedCalibrationError,
    [property: JsonPropertyName("properReward")] double ProperReward
);
