using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Themis.Inference.Models;

namespace Themis.Inference.Providers;

/// <summary>Reads the available model names from an Ollama conversational inference server.</summary>
public sealed class OllamaModelCatalog(
    HttpClient httpClient,
    ILogger<OllamaModelCatalog>? logger = null) : IOllamaModelCatalog
{
    private readonly HttpClient _httpClient =
        httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    private readonly ILogger<OllamaModelCatalog> _logger =
        logger ?? NullLogger<OllamaModelCatalog>.Instance;

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ListModelsAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync("api/tags", cancellationToken)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var catalog = await response.Content.ReadFromJsonAsync<OllamaTagsResponse>(
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (catalog?.Models is null)
                throw new InvalidDataException("The Ollama model catalog response did not contain a models list.");

            var models = catalog.Models.Select(static model =>
            {
                if (string.IsNullOrWhiteSpace(model.Name))
                    throw new InvalidDataException("The Ollama model catalog contained a model without a name.");
                return model.Name;
            }).ToArray();
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug("Retrieved {ModelCount} models from the Ollama catalog", models.Length);
            return models;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to retrieve the Ollama model catalog");
            throw;
        }
    }

    private sealed record OllamaTagsResponse(
        [property: JsonPropertyName("models")] IReadOnlyList<OllamaModelEntry>? Models);

    private sealed record OllamaModelEntry(
        [property: JsonPropertyName("name")] string? Name);
}
