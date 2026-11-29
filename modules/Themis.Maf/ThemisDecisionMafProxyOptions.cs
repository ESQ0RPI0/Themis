namespace Themis.Maf;

/// <summary>Controls how the MAF proxy treats instruction-like fields in decision requests.</summary>
public sealed record ThemisDecisionMafProxyOptions
{
    /// <summary>Gets whether request-owned MAF system messages are treated as model instructions.</summary>
    public bool TreatRequestSystemMessagesAsInstructions { get; init; } = true;

    /// <summary>Gets host-owned system instructions used by the secure proxy.</summary>
    public IReadOnlyList<string> TrustedSystemInstructions { get; init; } = [];
}
