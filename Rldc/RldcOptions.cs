namespace Rldc;

/// <summary>Configures the default Rldc services.</summary>
public sealed class RldcOptions
{
    /// <summary>Gets or sets the default inference model.</summary>
    public string DefaultModel { get; set; } = "english";

    /// <summary>Gets or sets the local TorchScript model bundle path.</summary>
    public string? ModelBundlePath { get; set; }

    /// <summary>Gets or sets the Hugging Face repository in owner/name format.</summary>
    public string? HuggingFaceRepositoryId { get; set; }

    /// <summary>Gets or sets the Hugging Face branch, tag, or commit.</summary>
    public string HuggingFaceRevision { get; set; } = "main";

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
