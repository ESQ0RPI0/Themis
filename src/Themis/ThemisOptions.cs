using Themis.Inference.Onnx;

namespace Themis;

/// <summary>Configures the default Themis services.</summary>
public sealed class ThemisOptions
{
    /// <summary>Gets or sets the local model name or Hugging Face model URL.</summary>
    public string? Model { get; set; }

    /// <summary>Gets or sets the absolute path to a prepared local ONNX bundle directory.</summary>
    /// <remarks>This is mutually exclusive with <see cref="Model"/> and does not require <c>THEMIS_MODEL_PATH</c>.</remarks>
    public string? ModelBundleDirectory { get; set; }

    /// <summary>Gets or sets an optional path that must match the required <c>THEMIS_MODEL_PATH</c> environment variable.</summary>
    public string? ModelStorageDirectory { get; set; }

    /// <summary>Gets or sets the default router model identifier.</summary>
    /// <remarks>When omitted, a local ONNX provider uses the bundle's manifest model ID; other providers use <c>english</c>.</remarks>
    public string? DefaultModel { get; set; }

    /// <summary>Gets or sets whether requests without an explicit model should use only <see cref="DefaultModel"/>.</summary>
    public bool RouteUnspecifiedRequestsToDefaultModel { get; set; }

    /// <summary>Gets or sets the local Hugging Face model cache directory.</summary>
    public string? HuggingFaceCacheDirectory { get; set; }

    /// <summary>Gets or sets the maximum number of cached models.</summary>
    public int ModelCacheCapacity { get; set; } = 4;

    /// <summary>Gets or sets whether typed tasks are detected automatically.</summary>
    public bool AutoTaskDetection { get; set; }

    /// <summary>Gets or sets whether runtime model acquisition may download remote model artifacts; disabled by default.</summary>
    public bool AllowModelDownloads { get; set; }

    /// <summary>Gets or sets RLCD-specific input preprocessing limits used by the default ONNX provider.</summary>
    public RlcdInputOptions Rlcd { get; set; } = new();
}
