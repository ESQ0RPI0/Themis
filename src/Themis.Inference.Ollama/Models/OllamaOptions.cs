namespace Themis.Inference.Models;

/// <summary>Configures access to an Ollama conversational inference server.</summary>
public sealed class OllamaOptions
{
    /// <summary>Gets or sets the base address of the Ollama HTTP API.</summary>
    public Uri Endpoint { get; set; } = new("http://localhost:11434/");

    /// <summary>Gets or sets the model used when an inference request does not name one.</summary>
    public string? DefaultModel { get; set; }
}
