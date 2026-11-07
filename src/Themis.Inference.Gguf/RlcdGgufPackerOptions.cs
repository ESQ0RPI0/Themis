using System.Text.Json.Serialization;

namespace Themis.Inference.Gguf.Runtime;

/// <summary>Configures source and file-selection defaults for RLCD GGUF packing.</summary>
public sealed class RlcdGgufPackerOptions
{
    /// <summary>Gets or sets the default Hugging Face repository.</summary>
    [JsonPropertyName("defaultRepository")]
    public string? DefaultRepository { get; set; }

    /// <summary>Gets or sets the default source revision.</summary>
    [JsonPropertyName("defaultRevision")]
    public string? DefaultRevision { get; set; }

    /// <summary>Gets or sets the default GGUF model file.</summary>
    [JsonPropertyName("defaultModelFile")]
    public string? DefaultModelFile { get; set; }

    /// <summary>Gets or sets the default safetensors decision-head file.</summary>
    [JsonPropertyName("defaultHeadFile")]
    public string? DefaultHeadFile { get; set; }

    /// <summary>Gets or sets the default tokenizer file.</summary>
    [JsonPropertyName("defaultTokenizerFile")]
    public string? DefaultTokenizerFile { get; set; }

    /// <summary>Gets or sets the default model configuration file.</summary>
    [JsonPropertyName("defaultConfigFile")]
    public string? DefaultConfigFile { get; set; }

    /// <summary>Gets or sets optional required supporting files.</summary>
    [JsonPropertyName("requiredSupportingFiles")]
    public IReadOnlyList<string> RequiredSupportingFiles { get; set; } = [];

    /// <summary>Gets or sets an optional allowlist of model filenames.</summary>
    [JsonPropertyName("supportedModelFiles")]
    public IReadOnlyList<string> SupportedModelFiles { get; set; } = [];

    /// <summary>Gets or sets allowed Hugging Face file names or repository paths.</summary>
    [JsonPropertyName("includeFileNames")]
    public IReadOnlyList<string> IncludeFileNames { get; set; } = [];

    /// <summary>Gets or sets excluded Hugging Face file names or repository paths.</summary>
    [JsonPropertyName("excludeFileNames")]
    public IReadOnlyList<string> ExcludeFileNames { get; set; } = [];

    /// <summary>Gets or sets allowed Hugging Face file extensions.</summary>
    [JsonPropertyName("includeExtensions")]
    public IReadOnlyList<string> IncludeExtensions { get; set; } = [];

    /// <summary>Gets or sets excluded Hugging Face file extensions.</summary>
    [JsonPropertyName("excludeExtensions")]
    public IReadOnlyList<string> ExcludeExtensions { get; set; } = [];
}
