using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Themis.Core;

/// <summary>Defines the tracing and metrics instrument names emitted by Themis decision inference.</summary>
public static class DecisionInferenceDiagnostics
{
    /// <summary>Gets the OpenTelemetry activity and meter source name.</summary>
    public const string InstrumentationName = "Themis.DecisionInference";

    internal static readonly ActivitySource ActivitySource = new(InstrumentationName);
    internal static readonly Meter Meter = new(InstrumentationName);
    internal static readonly Counter<long> InferenceCounter =
        Meter.CreateCounter<long>("themis.decision.inference", unit: "{call}");

    /// <summary>Records a provider call using a low-cardinality outcome tag.</summary>
    /// <param name="outcome">Outcome category for the provider call.</param>
    internal static void RecordProviderCall(string outcome)
    {
        var tags = new TagList { { "outcome", outcome } };
        InferenceCounter.Add(1, tags);
    }
}
