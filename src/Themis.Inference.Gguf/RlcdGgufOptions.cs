namespace Themis.Inference.Gguf.Runtime;

/// <summary>Configures typed RLCD GGUF inference through an external llama.cpp server.</summary>
public class RlcdGgufOptions
{
    /// <summary>Gets or sets the local directory containing a prepared bundle or source artifacts.</summary>
    public string? BundleDirectory { get; set; }

    /// <summary>Gets or sets a local source directory or Hugging Face model source to pack on demand.</summary>
    public string? Model { get; set; }

    /// <summary>Gets or sets whether to pack source artifacts when the bundle manifest is missing or invalid.</summary>
    public bool PackOnMissingManifest { get; set; }

    /// <summary>Gets or sets whether a remote source may be downloaded during on-demand packing.</summary>
    public bool AllowModelDownloads { get; set; }

    /// <summary>Gets or sets the llama.cpp token-embedding endpoint.</summary>
    public Uri EmbeddingsEndpoint { get; set; } = new("http://localhost:8080/embedding");

    /// <summary>Gets or sets the bundle-relative tokenizer path override.</summary>
    public string? TokenizerFile { get; set; }

    /// <summary>Gets or sets the bundle-relative decision-head path override.</summary>
    public string? HeadFile { get; set; }
}
