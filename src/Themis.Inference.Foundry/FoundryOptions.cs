namespace Themis.Inference.Foundry;

/// <summary>Configures the Microsoft Foundry project endpoint.</summary>
public sealed class FoundryOptions
{
    /// <summary>Gets or sets the absolute HTTPS endpoint of the Foundry project.</summary>
    public Uri? ProjectEndpoint { get; set; }

    /// <summary>Gets or sets whether request-owned MAF system messages are treated as instructions.</summary>
    public bool TreatMafSystemMessagesAsInstructions { get; set; } = true;

    /// <summary>Gets host-owned system instructions appended through the secure model boundary.</summary>
    public IReadOnlyList<string> TrustedSystemInstructions { get; set; } = [];
}
