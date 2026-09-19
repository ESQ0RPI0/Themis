using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record CalibrationMetrics([property: JsonPropertyName("confidence")] double Confidence, [property: JsonPropertyName("accuracy")] double Accuracy, [property: JsonPropertyName("entropy")] double Entropy, [property: JsonPropertyName("expectedCalibrationError")] double ExpectedCalibrationError, [property: JsonPropertyName("properReward")] double ProperReward);
