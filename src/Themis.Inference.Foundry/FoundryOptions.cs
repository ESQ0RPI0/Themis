namespace Themis.Inference.Foundry;

/// <summary>Configures the Microsoft Foundry project endpoint.</summary>
public sealed class FoundryOptions
{
    /// <summary>Gets or sets the absolute HTTPS endpoint of the Foundry project.</summary>
    public Uri? ProjectEndpoint { get; set; }
}
