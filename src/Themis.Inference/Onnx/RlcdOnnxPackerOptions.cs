using System.Text.Json.Serialization;

namespace Themis.Inference.Onnx;

/// <summary>Configures source and file-selection defaults for RLCD ONNX packing.</summary>
public sealed class RlcdOnnxPackerOptions
{
    /// <summary>Gets or sets the default Hugging Face repository or URL.</summary>
    [JsonPropertyName("defaultRepository")]
    public string? DefaultRepository { get; set; }

    /// <summary>Gets or sets the default repository revision.</summary>
    [JsonPropertyName("defaultRevision")]
    public string? DefaultRevision { get; set; } = "main";

    /// <summary>Gets or sets the default ONNX model file.</summary>
    [JsonPropertyName("defaultModelFile")]
    public string? DefaultModelFile { get; set; }

    /// <summary>Gets or sets the default tokenizer file.</summary>
    [JsonPropertyName("defaultTokenizerFile")]
    public string? DefaultTokenizerFile { get; set; }

    /// <summary>Gets or sets the optional default calibration/configuration file.</summary>
    [JsonPropertyName("defaultConfigFile")]
    public string? DefaultConfigFile { get; set; }

    /// <summary>Gets or sets the optional repository-relative default manifest template path.</summary>
    [JsonPropertyName("defaultManifestTemplateFile")]
    public string? DefaultManifestTemplateFile { get; set; }

    /// <summary>Gets or sets the default sequence length when the request does not specify one.</summary>
    [JsonPropertyName("defaultSequenceLength")]
    public int DefaultSequenceLength { get; set; } = 512;

    /// <summary>Gets or sets the default option width when the request does not specify one.</summary>
    [JsonPropertyName("defaultMaxOptions")]
    public int DefaultMaxOptions { get; set; } = 32;

    /// <summary>Gets or sets default external model data files.</summary>
    [JsonPropertyName("externalDataFiles")]
    public IReadOnlyList<string> ExternalDataFiles { get; set; } = [];

    /// <summary>Gets or sets default allowed file names or repository paths.</summary>
    [JsonPropertyName("includeFileNames")]
    public IReadOnlyList<string> IncludeFileNames { get; set; } = [];

    /// <summary>Gets or sets default excluded file names or repository paths.</summary>
    [JsonPropertyName("excludeFileNames")]
    public IReadOnlyList<string> ExcludeFileNames { get; set; } = [];

    /// <summary>Gets or sets default allowed file extensions.</summary>
    [JsonPropertyName("includeExtensions")]
    public IReadOnlyList<string> IncludeExtensions { get; set; } = [];

    /// <summary>Gets or sets default excluded file extensions.</summary>
    [JsonPropertyName("excludeExtensions")]
    public IReadOnlyList<string> ExcludeExtensions { get; set; } = [];
}
