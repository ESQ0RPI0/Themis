namespace Themis.Inference.Models;

/// <summary>Configures Hugging Face Hub model acquisition.</summary>
internal sealed class HuggingFaceModelSourceOptions
{
    /// <summary>Gets or sets the required local cache directory.</summary>
    public required string CacheDirectory { get; init; }

    /// <summary>Gets or sets whether cache misses may download remote artifacts.</summary>
    public bool AllowModelDownloads { get; init; }
}
