namespace Themis.Maf;

/// <summary>Collects host-owned instructions before secure MAF proxy registration.</summary>
public sealed class ThemisDecisionMafProxyOptionsBuilder
{
    /// <summary>Gets or sets host-owned system instructions for the secure proxy.</summary>
    public IReadOnlyList<string> TrustedSystemInstructions { get; set; } = [];
}
