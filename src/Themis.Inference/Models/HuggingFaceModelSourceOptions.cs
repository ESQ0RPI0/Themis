using Themis.Core;

namespace Themis.Inference.Models;

/// <summary>Configures Hugging Face Hub model acquisition.</summary>
internal sealed class HuggingFaceModelSourceOptions
{
    /// <summary>Gets or sets the required local cache directory.</summary>
    public required string CacheDirectory { get; init; }

    /// <summary>Gets or sets whether cache misses may download remote artifacts.</summary>
    public bool AllowModelDownloads { get; init; }

    /// <summary>Gets or sets whether raw ONNX repositories are packed when no manifest is present.</summary>
    public bool PackOnMissingManifest { get; init; }

    /// <summary>Gets file names or repository paths allowed in acquired bundles.</summary>
    public IReadOnlyList<string> IncludeFileNames { get; init; } = [];

    /// <summary>Gets file names or repository paths excluded from acquired bundles.</summary>
    public IReadOnlyList<string> ExcludeFileNames { get; init; } = [];

    /// <summary>Gets file extensions allowed in acquired bundles.</summary>
    public IReadOnlyList<string> IncludeExtensions { get; init; } = [];

    /// <summary>Gets file extensions excluded from acquired bundles.</summary>
    public IReadOnlyList<string> ExcludeExtensions { get; init; } = [];

    /// <summary>Gets optional host-owned integrity requirements for acquired artifacts.</summary>
    public ModelArtifactTrustPolicy? TrustPolicy { get; init; }
}
