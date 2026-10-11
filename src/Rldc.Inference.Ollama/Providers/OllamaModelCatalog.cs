using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Rldc.Inference.Models;

namespace Rldc.Inference.Providers;

/// <summary>Reads the available model names from an Ollama conversational inference server.</summary>
public sealed class OllamaModelCatalog(HttpClient httpClient) : IOllamaModelCatalog
{
    private readonly HttpClient _httpClient =
        httpClient ?? throw new ArgumentNullException(nameof(httpClient));

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ListModelsAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await _httpClient.GetAsync("api/tags", cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var catalog = await response.Content.ReadFromJsonAsync<OllamaTagsResponse>(
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (catalog?.Models is null)
            throw new InvalidDataException("The Ollama model catalog response did not contain a models list.");

        return catalog.Models.Select(static model =>
        {
            if (string.IsNullOrWhiteSpace(model.Name))
                throw new InvalidDataException("The Ollama model catalog contained a model without a name.");
            return model.Name;
        }).ToArray();
    }

    private sealed record OllamaTagsResponse(
        [property: JsonPropertyName("models")] IReadOnlyList<OllamaModelEntry>? Models);

    private sealed record OllamaModelEntry(
        [property: JsonPropertyName("name")] string? Name);
}
