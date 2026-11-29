using Themis.Inference.Onnx;
using Themis.Core;
using Themis.Core.Configuration;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Themis;

/// <summary>Configures the default Themis services.</summary>
public sealed class ThemisOptions : ThemisConfiguration
{
    /// <summary>The provider configuration key used by the unkeyed default ONNX provider.</summary>
    public const string DefaultOnnxProviderConfigurationKey = "onnx";

    /// <summary>Gets or sets the local model name or Hugging Face model URL.</summary>
    public string? Model { get; set; }

    /// <summary>Gets or sets the absolute path to a local ONNX bundle directory.</summary>
    /// <remarks>
    /// The directory may contain source artifacts when <see cref="PackOnMissingManifest"/> is enabled.
    /// This is mutually exclusive with <see cref="Model"/> and does not require <c>THEMIS_MODEL_PATH</c>.
    /// </remarks>
    public string? ModelBundleDirectory { get; set; }

    /// <summary>Gets or sets whether to pack source artifacts when a bundle manifest is missing or invalid.</summary>
    public bool PackOnMissingManifest { get; set; }

    /// <summary>Gets or sets an optional path that must match the required <c>THEMIS_MODEL_PATH</c> environment variable.</summary>
    public string? ModelStorageDirectory { get; set; }

    /// <summary>Gets or sets the default router model identifier.</summary>
    /// <remarks>When omitted, a local ONNX provider uses the bundle's manifest model ID; other providers use <c>english</c>.</remarks>
    public string? DefaultModel { get; set; }

    /// <summary>Gets or sets whether requests without an explicit model should use only <see cref="DefaultModel"/>.</summary>
    public bool RouteUnspecifiedRequestsToDefaultModel { get; set; }

    /// <summary>Gets or sets the local Hugging Face model cache directory.</summary>
    public string? HuggingFaceCacheDirectory { get; set; }

    /// <summary>Gets model file names or repository paths allowed in Hugging Face model artifacts.</summary>
    [JsonPropertyName("huggingFaceIncludeFileNames")]
    public IReadOnlyList<string> HuggingFaceIncludeFileNames { get; set; } = [];

    /// <summary>Gets model file names or repository paths excluded from Hugging Face model artifacts.</summary>
    [JsonPropertyName("huggingFaceExcludeFileNames")]
    public IReadOnlyList<string> HuggingFaceExcludeFileNames { get; set; } = [];

    /// <summary>Gets file extensions allowed in Hugging Face model artifacts.</summary>
    [JsonPropertyName("huggingFaceIncludeExtensions")]
    public IReadOnlyList<string> HuggingFaceIncludeExtensions { get; set; } = [];

    /// <summary>Gets file extensions excluded from Hugging Face model artifacts.</summary>
    [JsonPropertyName("huggingFaceExcludeExtensions")]
    public IReadOnlyList<string> HuggingFaceExcludeExtensions { get; set; } = [];

    /// <summary>Gets or sets optional externally pinned requirements for remote model acquisition.</summary>
    [JsonPropertyName("modelArtifactTrustPolicy")]
    public ModelArtifactTrustPolicy? ModelArtifactTrustPolicy { get; set; }

    /// <summary>Gets or sets the maximum number of cached models.</summary>
    public int ModelCacheCapacity { get; set; } = 4;

    /// <summary>Gets or sets whether typed tasks are detected automatically.</summary>
    public bool AutoTaskDetection { get; set; }

    /// <summary>Gets or sets whether runtime model acquisition may download remote model artifacts; disabled by default.</summary>
    public bool AllowModelDownloads { get; set; }

    /// <summary>Gets or sets RLCD-specific input preprocessing limits used by the default ONNX provider.</summary>
    public RlcdInputOptions Rlcd { get; set; } = new();
}
