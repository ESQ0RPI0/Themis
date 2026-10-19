using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Inference.Models;
using Themis.Common.Exceptions;

namespace Themis.Inference.Providers;

/// <summary>Runs conversational inference through the Ollama chat API.</summary>
public sealed class OllamaInferenceProvider : IInferenceProvider
{
    private readonly HttpClient _httpClient;
    private readonly OllamaOptions _options;
    private readonly ILogger<OllamaInferenceProvider> _logger;
    private static readonly InferenceProviderCapabilities ProviderCapabilities = new(
        SupportsTools: true,
        SupportsStructuredOutput: true,
        SupportsStreaming: true);

    /// <summary>Creates an Ollama provider using the supplied HTTP client and options.</summary>
    /// <param name="httpClient">Client configured for the Ollama API.</param>
    /// <param name="options">Ollama endpoint and default model configuration.</param>
    /// <param name="logger">Optional logger for Ollama request events.</param>
    public OllamaInferenceProvider(
        HttpClient httpClient,
        OllamaOptions options,
        ILogger<OllamaInferenceProvider>? logger = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? NullLogger<OllamaInferenceProvider>.Instance;
    }

    /// <inheritdoc />
    public InferenceProviderCapabilities Capabilities => ProviderCapabilities;

    /// <inheritdoc />
    public async Task<InferenceResponse> CompleteAsync(
        InferenceRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Messages);
        ArgumentNullException.ThrowIfNull(request.Options);
        ValidateOptions(request.Options);

        var model = ResolveModel(request);
        var ollamaRequest = CreateRequest(request, model, stream: false);
        try
        {
            using var response = await _httpClient.PostAsJsonAsync(
                "api/chat",
                ollamaRequest,
                cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            var ollamaResponse = await response.Content.ReadFromJsonAsync<OllamaChatResponse>(
                cancellationToken: cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException("The Ollama chat response was empty.");
            var result = ToInferenceResponse(ollamaResponse, model);
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug(
                    "Ollama chat completed for {ModelId} with {MessageCount} messages and {PromptTokens}/{CompletionTokens} tokens",
                    model,
                    request.Messages.Count,
                    result.Usage?.PromptTokens,
                    result.Usage?.CompletionTokens);
            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Ollama chat failed for {ModelId} with {MessageCount} messages",
                model,
                request.Messages.Count);
            throw;
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<InferenceResponseUpdate> StreamAsync(
        InferenceRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Messages);
        ArgumentNullException.ThrowIfNull(request.Options);
        ValidateOptions(request.Options);
        var model = ResolveModel(request);
        if (_logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug(
                "Starting Ollama chat stream for {ModelId} with {MessageCount} messages",
                model,
                request.Messages.Count);
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "api/chat")
        {
            Content = JsonContent.Create(CreateRequest(request, model, stream: true))
        };
        using var response = await SendStreamingRequestAsync(httpRequest, model, request.Messages.Count, cancellationToken)
            .ConfigureAwait(false);

        await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);
        using var reader = new StreamReader(responseStream);
        var receivedResponse = false;
        var receivedFinalUpdate = false;
        IReadOnlyList<OllamaToolCallResponse>? pendingToolCalls = null;
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            receivedResponse = true;
            OllamaChatResponse ollamaResponse;
            try
            {
                ollamaResponse = JsonSerializer.Deserialize<OllamaChatResponse>(line)
                    ?? throw new InvalidDataException("The Ollama streaming response contained an empty update.");
            }
            catch (JsonException exception)
            {
                _logger.LogError(exception, "Ollama stream returned invalid JSON for {ModelId}", model);
                throw;
            }
            var text = ollamaResponse.Message?.Content;
            var usage = GetUsage(ollamaResponse);
            var isFinal = ollamaResponse.Done;
            if (ollamaResponse.Message?.ToolCalls is { Count: > 0 } responseToolCalls)
                pendingToolCalls = responseToolCalls;
            var toolCalls = isFinal ? ConvertToolCalls(pendingToolCalls) : null;
            if (isFinal)
                receivedFinalUpdate = true;

            if (!string.IsNullOrEmpty(text) || toolCalls is { Length: > 0 } || usage is not null || isFinal)
            {
                yield return new InferenceResponseUpdate(
                    text,
                    string.IsNullOrWhiteSpace(ollamaResponse.Model) ? model : ollamaResponse.Model,
                    toolCalls,
                    usage,
                    isFinal);
            }
        }

        if (!receivedResponse)
        {
            _logger.LogWarning("Ollama stream returned no updates for {ModelId}", model);
            throw new InvalidDataException("The Ollama streaming response contained no updates.");
        }
        if (!receivedFinalUpdate)
        {
            _logger.LogWarning("Ollama stream ended before its final update for {ModelId}", model);
            throw new InvalidDataException("The Ollama streaming response ended before its final update.");
        }
    }

    private string ResolveModel(InferenceRequest request)
    {
        var model = string.IsNullOrWhiteSpace(request.Model)
            ? _options.DefaultModel
            : request.Model;
        return !string.IsNullOrWhiteSpace(model)
            ? model
            : throw new ThemisConfigurationException(
                "An Ollama model must be provided in the inference request or OllamaOptions.DefaultModel.");
    }

    private async Task<HttpResponseMessage> SendStreamingRequestAsync(
        HttpRequestMessage request,
        string model,
        int messageCount,
        CancellationToken cancellationToken)
    {
        HttpResponseMessage? response = null;
        try
        {
            response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return response;
        }
        catch (OperationCanceledException)
        {
            response?.Dispose();
            throw;
        }
        catch (Exception exception)
        {
            response?.Dispose();
            _logger.LogError(
                exception,
                "Ollama stream request failed for {ModelId} with {MessageCount} messages",
                model,
                messageCount);
            throw;
        }
    }

    private static void ValidateOptions(InferenceOptions options)
    {
        if (options.FrequencyPenalty is not null)
            throw new NotSupportedException(
                "Ollama does not support frequency penalties through its chat API.");
        if (options.PresencePenalty is not null)
            throw new NotSupportedException(
                "Ollama does not support presence penalties through its chat API.");
    }

    private static OllamaChatRequest CreateRequest(InferenceRequest request, string model, bool stream)
    {
        var messages = request.Messages.Select(static message => new OllamaChatMessage(
            message.Role,
            message.Content,
            message.ToolCalls?.Select(static call => new OllamaToolCall(
                "function",
                new OllamaFunctionCall(
                    call.Name,
                    call.Arguments.Clone()))).ToArray(),
            message.ToolName)).ToArray();
        var options = new OllamaInferenceOptions(
            request.Options.Temperature,
            request.Options.MaxTokens,
            request.Options.TopP,
            ConvertSeed(request.Options.Seed),
            request.Options.StopSequences);
        var tools = request.Tools?.Select(static tool =>
            new OllamaTool("function", new OllamaFunction(tool.Name, tool.Description, tool.Parameters)))
            .ToArray();
        object? format = request.ResponseFormat is null
            ? null
            : request.ResponseFormat.JsonSchema is { } schema
                ? schema
                : "json";
        return new OllamaChatRequest(model, messages, stream, options, tools, format);
    }

    private static int? ConvertSeed(long? seed)
    {
        if (seed is null)
            return null;
        if (seed < int.MinValue || seed > int.MaxValue)
            throw new NotSupportedException(
                "Ollama supports only 32-bit sampling seeds, but the requested seed is outside that range.");
        return (int)seed.Value;
    }

    private static InferenceResponse ToInferenceResponse(OllamaChatResponse response, string model)
    {
        var message = response.Message
            ?? throw new InvalidDataException("The Ollama chat response did not contain a message.");
        var toolCalls = ConvertToolCalls(message.ToolCalls);
        var text = message.Content
            ?? (toolCalls is { Length: > 0 }
                ? string.Empty
                : throw new InvalidDataException("The Ollama chat response did not contain message content."));
        return new InferenceResponse(
            text,
            string.IsNullOrWhiteSpace(response.Model) ? model : response.Model,
            Usage: GetUsage(response),
            ToolCalls: toolCalls);
    }

    private static TokenUsage? GetUsage(OllamaChatResponse response) =>
        response.PromptEvaluationCount is int promptTokens &&
        response.EvaluationCount is int completionTokens
            ? new TokenUsage(promptTokens, completionTokens)
            : null;

    private static InferenceToolCall[]? ConvertToolCalls(
        IReadOnlyList<OllamaToolCallResponse>? source)
    {
        if (source is null || source.Count == 0)
            return null;

        return source.Select(static call =>
        {
            var function = call.Function
                ?? throw new InvalidDataException("An Ollama tool call did not contain a function.");
            if (string.IsNullOrWhiteSpace(function.Name))
                throw new InvalidDataException("An Ollama tool call did not contain a function name.");
            var arguments = function.Arguments is { ValueKind: JsonValueKind.Object } value
                ? value.Clone()
                : throw new InvalidDataException(
                    $"Ollama tool call '{function.Name}' did not contain JSON object arguments.");
            return new InferenceToolCall(function.Name, arguments, call.Id);
        }).ToArray();
    }

    private sealed record OllamaChatRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] IReadOnlyList<OllamaChatMessage> Messages,
        [property: JsonPropertyName("stream")] bool Stream,
        [property: JsonPropertyName("options")] OllamaInferenceOptions Options,
        [property: JsonPropertyName("tools")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        IReadOnlyList<OllamaTool>? Tools,
        [property: JsonPropertyName("format")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        object? Format);

    private sealed record OllamaChatMessage(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] string Content,
        [property: JsonPropertyName("tool_calls")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        IReadOnlyList<OllamaToolCall>? ToolCalls,
        [property: JsonPropertyName("tool_name")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? ToolName);

    private sealed record OllamaInferenceOptions(
        [property: JsonPropertyName("temperature")] double Temperature,
        [property: JsonPropertyName("num_predict")] int MaxTokens,
        [property: JsonPropertyName("top_p")] double TopP,
        [property: JsonPropertyName("seed")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        int? Seed,
        [property: JsonPropertyName("stop")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        IReadOnlyList<string>? StopSequences);

    private sealed record OllamaTool(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("function")] OllamaFunction Function);

    private sealed record OllamaFunction(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("description")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Description,
        [property: JsonPropertyName("parameters")] JsonElement Parameters);

    private sealed record OllamaToolCall(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("function")] OllamaFunctionCall Function);

    private sealed record OllamaFunctionCall(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("arguments")] JsonElement Arguments);

    private sealed record OllamaChatResponse(
        [property: JsonPropertyName("model")] string? Model,
        [property: JsonPropertyName("message")] OllamaMessageResponse? Message,
        [property: JsonPropertyName("prompt_eval_count")] int? PromptEvaluationCount,
        [property: JsonPropertyName("eval_count")] int? EvaluationCount,
        [property: JsonPropertyName("done")] bool Done = false);

    private sealed record OllamaMessageResponse(
        [property: JsonPropertyName("role")] string? Role,
        [property: JsonPropertyName("content")] string? Content,
        [property: JsonPropertyName("tool_calls")] IReadOnlyList<OllamaToolCallResponse>? ToolCalls);

    private sealed record OllamaToolCallResponse(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("function")] OllamaFunctionResponse? Function);

    private sealed record OllamaFunctionResponse(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("arguments")] JsonElement? Arguments);
}
