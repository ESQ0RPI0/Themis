namespace Rldc;

/// <summary>Configures the default Rldc services.</summary>
public sealed class RldcOptions
{
    /// <summary>Gets or sets the local model name or Hugging Face model URL.</summary>
    public string? Model { get; set; }

    /// <summary>Gets or sets an optional path that must match the required <c>RLDC_MODEL_PATH</c> environment variable.</summary>
    public string? ModelStorageDirectory { get; set; }

    /// <summary>Gets or sets the default router model identifier.</summary>
    public string DefaultModel { get; set; } = "english";

    /// <summary>Gets or sets the local Hugging Face model cache directory.</summary>
    public string? HuggingFaceCacheDirectory { get; set; }

    /// <summary>Gets or sets the maximum number of cached models.</summary>
    public int ModelCacheCapacity { get; set; } = 4;

    /// <summary>Gets or sets whether typed tasks are detected automatically.</summary>
    public bool AutoTaskDetection { get; set; }

    /// <summary>Gets or sets whether runtime model acquisition may download remote model artifacts; disabled by default.</summary>
    public bool AllowModelDownloads { get; set; }
}
