namespace Themis.Inference.Models;

/// <summary>Configures access to an Ollama System One decision inference server.</summary>
public sealed class OllamaOptions
{
    /// <summary>Gets or sets the base address of the Ollama HTTP API.</summary>
    public Uri Endpoint { get; set; } = new("http://localhost:11434/");
}
