namespace Rldc.Maf;

/// <summary>Configures the Rldc Microsoft Agent Framework integration.</summary>
public sealed class RldcMafOptions
{
    /// <summary>Gets or sets the model used by the chat adapter.</summary>
    public string Model { get; set; } = "english";

    /// <summary>Gets or sets the default sampling temperature used when a chat request omits it.</summary>
    public double Temperature { get; set; }

    /// <summary>Gets or sets the default maximum output-token count when a chat request omits it.</summary>
    public int MaxOutputTokens { get; set; } = 256;

    /// <summary>Gets or sets the default nucleus-sampling probability when a chat request omits it.</summary>
    public double TopP { get; set; } = 1;
}
