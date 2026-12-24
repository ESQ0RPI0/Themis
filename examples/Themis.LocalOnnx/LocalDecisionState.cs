namespace Themis.LocalOnnx;

/// <summary>Represents the synthetic support scenario sent to the local model.</summary>
/// <param name="Summary">Customer-visible issue summary.</param>
/// <param name="Impact">Observed customer and operational impact.</param>
/// <param name="CallbackRequested">Whether the customer asked for a callback.</param>
public sealed record LocalDecisionState(
    string Summary,
    string Impact,
    bool CallbackRequested);
