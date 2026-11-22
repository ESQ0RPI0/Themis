using System.Net.Http.Json;
using System.Text.Json;

namespace Themis.Inference.Gguf.Runtime;

/// <summary>Implements the llama.cpp embeddings HTTP protocol used by the GGUF provider.</summary>
internal sealed class LlamaCppEmbeddingClient : IGgufEmbeddingClient
{
    private readonly HttpClient _httpClient;
    private readonly Uri _embeddingsEndpoint;

    /// <summary>Creates an embedding client for an externally managed llama.cpp endpoint.</summary>
    /// <param name="httpClient">Host-managed HTTP client.</param>
    /// <param name="embeddingsEndpoint">Absolute embedding endpoint URI.</param>
    public LlamaCppEmbeddingClient(HttpClient httpClient, Uri embeddingsEndpoint)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _embeddingsEndpoint = embeddingsEndpoint ?? throw new ArgumentNullException(nameof(embeddingsEndpoint));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IReadOnlyList<float[]>>> GetEmbeddingsAsync(
        IReadOnlyList<IReadOnlyList<int>> tokenSequences,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tokenSequences);
        using var response = await _httpClient.PostAsJsonAsync(
            _embeddingsEndpoint,
            new EmbeddingsRequest(tokenSequences),
            cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new HttpRequestException(
                $"The llama.cpp embeddings endpoint returned {(int)response.StatusCode} " +
                $"{response.ReasonPhrase}: {detail}",
                null,
                response.StatusCode);
        }

        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return LlamaCppEmbeddingResponseParser.ReadBatch(document.RootElement, tokenSequences.Count);
    }

    private sealed record EmbeddingsRequest(IReadOnlyList<IReadOnlyList<int>> Content);
}
