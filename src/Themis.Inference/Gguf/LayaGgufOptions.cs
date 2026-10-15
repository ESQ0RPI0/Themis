namespace Themis.Inference.Gguf;

/// <summary>Configures typed Laya GGUF inference through an external llama.cpp server.</summary>
public sealed class LayaGgufOptions
{
    /// <summary>Gets or sets the local directory containing the packed Laya GGUF bundle.</summary>
    public string? BundleDirectory { get; set; }

    /// <summary>Gets or sets the llama.cpp token-embedding endpoint.</summary>
    public Uri EmbeddingsEndpoint { get; set; } = new("http://localhost:8080/embedding");
}
