namespace Rldc;

/// <summary>Configures the default Rldc services.</summary>
public sealed class RldcOptions
{
    /// <summary>Gets or sets the local model name or Hugging Face model URL.</summary>
    public string? Model { get; set; }

    /// <summary>Gets or sets the directory containing named local model bundles.</summary>
    public string ModelStorageDirectory { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rldc", "models");

    /// <summary>Gets or sets the default router model identifier.</summary>
    public string DefaultModel { get; set; } = "english";

    /// <summary>Gets or sets the local Hugging Face model cache directory.</summary>
    public string? HuggingFaceCacheDirectory { get; set; }

    /// <summary>Gets or sets the optional Hugging Face access token.</summary>
    public string? HuggingFaceAccessToken { get; set; }

    /// <summary>Gets or sets whether HF_TOKEN may provide the access token.</summary>
    public bool HuggingFaceReadTokenFromEnvironment { get; set; } = true;

    /// <summary>Gets or sets whether deterministic inference is explicitly enabled.</summary>
    public bool UseDeterministicProvider { get; set; }

    /// <summary>Gets or sets the maximum number of cached models.</summary>
    public int ModelCacheCapacity { get; set; } = 4;

    /// <summary>Gets or sets whether typed tasks are detected automatically.</summary>
    public bool AutoTaskDetection { get; set; }
}
