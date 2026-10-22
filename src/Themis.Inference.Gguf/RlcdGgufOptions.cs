namespace Themis.Inference.Gguf.Runtime;

/// <summary>Configures typed RLCD GGUF inference through an external llama.cpp server.</summary>
public class RlcdGgufOptions
{
    /// <summary>Gets or sets the local directory containing the packed RLCD GGUF bundle.</summary>
    public string? BundleDirectory { get; set; }

    /// <summary>Gets or sets the llama.cpp token-embedding endpoint.</summary>
    public Uri EmbeddingsEndpoint { get; set; } = new("http://localhost:8080/embedding");
}
