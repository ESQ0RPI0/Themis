namespace Themis.Inference.Models;

/// <summary>Discovers models available from an Ollama conversational inference server.</summary>
public interface IOllamaModelCatalog
{
    /// <summary>Lists the names of models available to the configured Ollama server.</summary>
    /// <param name="cancellationToken">Token used to cancel model discovery.</param>
    /// <returns>The available Ollama model names.</returns>
    Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken cancellationToken = default);
}
