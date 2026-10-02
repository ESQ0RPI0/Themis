namespace Rldc.Inference.Models;

/// <summary>Configures Hugging Face Hub model acquisition.</summary>
internal sealed class HuggingFaceModelSourceOptions
{
    /// <summary>Gets or sets the required local cache directory.</summary>
    public required string CacheDirectory { get; init; }

    /// <summary>Gets or sets the Hub hostname.</summary>
    public Uri HubBaseUri { get; set; } = new("https://huggingface.co/");
}
