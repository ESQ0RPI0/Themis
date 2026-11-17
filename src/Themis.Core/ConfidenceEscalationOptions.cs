namespace Themis.Core;

/// <summary>Configures an opt-in, measured-confidence escalation provider.</summary>
public sealed record ConfidenceEscalationOptions
{
    /// <summary>Gets the model used by the escalation provider.</summary>
    public required string EscalationModel { get; init; }

    /// <summary>Gets per-question confidence thresholds; no universal thresholds are supplied.</summary>
    public required IReadOnlyDictionary<string, double> QuestionThresholds { get; init; }

    /// <summary>Gets the maximum number of provider calls in a path: one or primary plus escalation.</summary>
    public required int MaximumHops { get; init; }

    /// <summary>Gets the maximum concurrent escalation calls.</summary>
    public required int MaximumConcurrency { get; init; }

    /// <summary>Gets an optional timeout for the escalation call.</summary>
    public TimeSpan? EscalationTimeout { get; init; }

    /// <summary>Gets an optional maximum number of escalations allowed in a rolling minute.</summary>
    public int? MaximumEscalationsPerMinute { get; init; }

    /// <summary>Validates configured thresholds and resource bounds.</summary>
    /// <exception cref="ArgumentException">A required setting or question threshold is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A numeric setting is outside its supported range.</exception>
    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(EscalationModel);
        ArgumentNullException.ThrowIfNull(QuestionThresholds);
        if (QuestionThresholds.Count == 0)
            throw new ArgumentException("At least one question confidence threshold is required.", nameof(QuestionThresholds));
        foreach (var (questionId, threshold) in QuestionThresholds)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(questionId);
            if (!double.IsFinite(threshold) || threshold is < 0 or > 1)
                throw new ArgumentOutOfRangeException(nameof(QuestionThresholds), $"Threshold for '{questionId}' must be between 0 and 1.");
        }

        if (MaximumHops is < 1 or > 2)
            throw new ArgumentOutOfRangeException(nameof(MaximumHops), "MaximumHops must be one or two for this two-provider policy.");
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumConcurrency);
        if (EscalationTimeout is { } timeout && timeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(EscalationTimeout));
        if (MaximumEscalationsPerMinute is <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumEscalationsPerMinute));
    }
}
