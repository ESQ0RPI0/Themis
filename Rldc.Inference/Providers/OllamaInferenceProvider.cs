using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Rldc.Common;
using Rldc.Common.Requests;
using Rldc.Common.Responses;
using Rldc.Core.Interfaces;
using Rldc.Inference.Models;

namespace Rldc.Inference.Providers;

/// <summary>Runs conversational inference through the Ollama chat API.</summary>
public sealed class OllamaInferenceProvider : IInferenceProvider
{
    private readonly HttpClient _httpClient;
    private readonly OllamaOptions _options;

    /// <summary>Creates an Ollama provider using the supplied HTTP client and options.</summary>
    /// <param name="httpClient">Client configured for the Ollama API.</param>
    /// <param name="options">Ollama endpoint and default model configuration.</param>
    public OllamaInferenceProvider(HttpClient httpClient, OllamaOptions options)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc />
    public async Task<InferenceResponse> CompleteAsync(
        InferenceRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Messages);
        ArgumentNullException.ThrowIfNull(request.Options);

        var model = string.IsNullOrWhiteSpace(request.Model)
            ? _options.DefaultModel
            : request.Model;
        if (string.IsNullOrWhiteSpace(model))
            throw new InvalidOperationException(
                "An Ollama model must be provided in the inference request or OllamaOptions.DefaultModel.");

        var ollamaRequest = new OllamaChatRequest(
            model,
            request.Messages,
            false,
            new OllamaInferenceOptions(
                request.Options.Temperature,
                request.Options.MaxTokens,
                request.Options.TopP));
        using var response = await _httpClient.PostAsJsonAsync(
            "api/chat",
            ollamaRequest,
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var ollamaResponse = await response.Content.ReadFromJsonAsync<OllamaChatResponse>(
            cancellationToken: cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("The Ollama chat response was empty.");
        var text = ollamaResponse.Message?.Content
            ?? throw new InvalidDataException("The Ollama chat response did not contain message content.");
        var usage = ollamaResponse.PromptEvaluationCount is int promptTokens &&
                    ollamaResponse.EvaluationCount is int completionTokens
            ? new TokenUsage(promptTokens, completionTokens)
            : null;

        return new InferenceResponse(
            text,
            string.IsNullOrWhiteSpace(ollamaResponse.Model) ? model : ollamaResponse.Model,
            Usage: usage);
    }

    private sealed record OllamaChatRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] IReadOnlyList<ChatMessage> Messages,
        [property: JsonPropertyName("stream")] bool Stream,
        [property: JsonPropertyName("options")] OllamaInferenceOptions Options);

    private sealed record OllamaInferenceOptions(
        [property: JsonPropertyName("temperature")] double Temperature,
        [property: JsonPropertyName("num_predict")] int MaxTokens,
        [property: JsonPropertyName("top_p")] double TopP);

    private sealed record OllamaChatResponse(
        [property: JsonPropertyName("model")] string? Model,
        [property: JsonPropertyName("message")] OllamaChatMessage? Message,
        [property: JsonPropertyName("prompt_eval_count")] int? PromptEvaluationCount,
        [property: JsonPropertyName("eval_count")] int? EvaluationCount);

    private sealed record OllamaChatMessage(
        [property: JsonPropertyName("content")] string? Content);
}
