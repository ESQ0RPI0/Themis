namespace Themis.Maf;

/// <summary>Configures the Themis Microsoft Agent Framework integration.</summary>
public sealed class ThemisMafOptions
{
    /// <summary>Gets or sets the model used by the chat adapter.</summary>
    public string Model { get; set; } = "english";

    /// <summary>Gets or sets the default sampling temperature used when a chat request omits it.</summary>
    public double Temperature { get; set; }

    /// <summary>Gets or sets the default maximum output-token count when a chat request omits it.</summary>
    public int MaxOutputTokens { get; set; } = 256;

    /// <summary>Gets or sets the default nucleus-sampling probability when a chat request omits it.</summary>
    public double TopP { get; set; } = 1;

    /// <summary>Gets or sets whether function tools may be sent to the provider.</summary>
    public bool EnableToolCalls { get; set; }

    /// <summary>Gets or sets whether JSON response formats may be sent to the provider.</summary>
    public bool EnableStructuredOutput { get; set; }

    /// <summary>Gets or sets whether the adapter uses provider streaming instead of buffered responses.</summary>
    public bool EnableStreaming { get; set; }

    /// <summary>Gets or sets default stop sequences for providers that support them.</summary>
    public IReadOnlyList<string>? StopSequences { get; set; }

    /// <summary>Gets or sets an optional default deterministic sampling seed.</summary>
    public long? Seed { get; set; }
}
