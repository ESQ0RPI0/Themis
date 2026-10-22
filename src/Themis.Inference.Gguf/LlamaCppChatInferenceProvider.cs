using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Themis.Common;
using Themis.Common.Exceptions;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;

namespace Themis.Inference.Gguf.Runtime;

/// <summary>Runs conversational inference through the llama.cpp OpenAI-compatible chat endpoint.</summary>
public sealed class LlamaCppChatInferenceProvider : IInferenceProvider
{
    private readonly HttpClient _httpClient;
    private readonly LlamaCppChatOptions _options;
    private readonly ILogger<LlamaCppChatInferenceProvider> _logger;
    private static readonly InferenceProviderCapabilities ProviderCapabilities = new(
        SupportsTools: true,
        SupportsStructuredOutput: true);

    /// <summary>Creates a provider using the supplied HTTP client and endpoint options.</summary>
    /// <param name="httpClient">Client for the externally managed llama.cpp endpoint.</param>
    /// <param name="options">Chat-completions endpoint and optional default model.</param>
    /// <param name="logger">Optional logger for chat request events.</param>
    public LlamaCppChatInferenceProvider(
        HttpClient httpClient,
        IOptions<LlamaCppChatOptions> options,
        ILogger<LlamaCppChatInferenceProvider>? logger = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value ?? throw new ThemisConfigurationException("llama.cpp chat options are missing.");
        if (!_options.ChatCompletionsEndpoint.IsAbsoluteUri ||
            (_options.ChatCompletionsEndpoint.Scheme is not "http" and not "https") ||
            !string.IsNullOrEmpty(_options.ChatCompletionsEndpoint.Query) ||
            !string.IsNullOrEmpty(_options.ChatCompletionsEndpoint.Fragment))
        {
            throw new ThemisConfigurationException(
                "LlamaCppChatOptions.ChatCompletionsEndpoint must be an absolute HTTP or HTTPS URI without a query or fragment.");
        }

        _logger = logger ?? NullLogger<LlamaCppChatInferenceProvider>.Instance;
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
        cancellationToken.ThrowIfCancellationRequested();

        var model = ResolveModel(request);
        var payload = CreateRequest(request, model);
        try
        {
            using var response = await _httpClient.PostAsJsonAsync(
                _options.ChatCompletionsEndpoint,
                payload,
                cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var detail = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                throw new HttpRequestException(
                    $"The llama.cpp chat endpoint returned {(int)response.StatusCode} " +
                    $"{response.ReasonPhrase}: {detail}",
                    null,
                    response.StatusCode);
            }

            var chatResponse = await response.Content.ReadFromJsonAsync<OpenAiChatCompletionResponse>(
                cancellationToken: cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException("The llama.cpp chat response was empty.");
            var result = ToInferenceResponse(chatResponse, model);
            if (_logger.IsEnabled(LogLevel.Debug))
                _logger.LogDebug(
                    "llama.cpp chat completed for {ModelId} with {MessageCount} messages and {PromptTokens}/{CompletionTokens} tokens",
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
                "llama.cpp chat failed for {ModelId} with {MessageCount} messages",
                model,
                request.Messages.Count);
            throw;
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
                "A llama.cpp model must be provided in the inference request or LlamaCppChatOptions.DefaultModel.");
    }

    private static OpenAiChatCompletionRequest CreateRequest(InferenceRequest request, string model)
    {
        if (request.Messages.Count == 0)
            throw new ArgumentException("At least one chat message is required.", nameof(request));

        var seed = ConvertSeed(request.Options.Seed);
        var messages = request.Messages.Select(MapMessage).ToArray();
        var tools = request.Tools?.Select(static tool =>
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(tool.Name);
            if (tool.Parameters.ValueKind is not JsonValueKind.Object)
                throw new ArgumentException(
                    $"Tool '{tool.Name}' parameters must be a JSON object.",
                    nameof(request));
            return new OpenAiTool(
                "function",
                new OpenAiFunction(tool.Name, tool.Description, tool.Parameters.Clone()));
        }).ToArray();
        var responseFormat = CreateResponseFormat(request.ResponseFormat);
        return new OpenAiChatCompletionRequest(
            model,
            messages,
            request.Options.Temperature,
            request.Options.MaxTokens,
            request.Options.TopP,
            request.Options.StopSequences,
            seed,
            request.Options.FrequencyPenalty,
            request.Options.PresencePenalty,
            tools,
            responseFormat);
    }

    private static OpenAiChatMessage MapMessage(ChatMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(message.Role);
        var toolCalls = message.ToolCalls?.Select(static call =>
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(call.Name);
            if (call.Arguments.ValueKind is not JsonValueKind.Object)
                throw new ArgumentException(
                    $"Tool call '{call.Name}' arguments must be a JSON object.",
                    nameof(message));
            return new OpenAiToolCall(
                call.CallId,
                "function",
                new OpenAiFunctionCall(call.Name, call.Arguments.GetRawText()));
        }).ToArray();
        return new OpenAiChatMessage(
            message.Role,
            message.Content,
            toolCalls,
            message.ToolCallId,
            message.ToolName);
    }

    private static OpenAiResponseFormat? CreateResponseFormat(InferenceResponseFormat? format)
    {
        if (format is null)
            return null;
        if (format.JsonSchema is not { } schema)
            return new OpenAiResponseFormat("json_object");
        if (schema.ValueKind is not JsonValueKind.Object)
            throw new ArgumentException("The response JSON schema must be an object.", nameof(format));

        return new OpenAiResponseFormat(
            "json_schema",
            new OpenAiJsonSchema(
                string.IsNullOrWhiteSpace(format.Name) ? "response" : format.Name,
                format.Description,
                schema.Clone()));
    }

    private static int? ConvertSeed(long? seed)
    {
        if (seed is null)
            return null;
        if (seed < int.MinValue || seed > int.MaxValue)
            throw new NotSupportedException(
                "llama.cpp OpenAI-compatible chat supports only 32-bit sampling seeds.");
        return (int)seed.Value;
    }

    private static InferenceResponse ToInferenceResponse(OpenAiChatCompletionResponse response, string model)
    {
        var choice = response.Choices?.FirstOrDefault()
            ?? throw new InvalidDataException("The llama.cpp chat response did not contain a choice.");
        var message = choice.Message
            ?? throw new InvalidDataException("The llama.cpp chat response did not contain a message.");
        var toolCalls = ConvertToolCalls(message.ToolCalls);
        var text = message.Content
            ?? (toolCalls is { Length: > 0 }
                ? string.Empty
                : throw new InvalidDataException("The llama.cpp chat response did not contain message content."));
        var usage = response.Usage is { } responseUsage
            ? CreateUsage(responseUsage)
            : null;
        return new InferenceResponse(
            text,
            string.IsNullOrWhiteSpace(response.Model) ? model : response.Model,
            Usage: usage,
            ToolCalls: toolCalls);
    }

    private static TokenUsage? CreateUsage(OpenAiUsage usage)
    {
        if (usage.PromptTokens is null || usage.CompletionTokens is null)
            return null;
        if (usage.PromptTokens < 0 || usage.CompletionTokens < 0)
            throw new InvalidDataException("The llama.cpp chat response returned negative token counts.");
        return new TokenUsage(usage.PromptTokens.Value, usage.CompletionTokens.Value);
    }

    private static InferenceToolCall[]? ConvertToolCalls(IReadOnlyList<OpenAiToolCallResponse>? source)
    {
        if (source is null || source.Count == 0)
            return null;

        return source.Select(static call =>
        {
            var function = call.Function
                ?? throw new InvalidDataException("A llama.cpp tool call did not contain a function.");
            if (string.IsNullOrWhiteSpace(function.Name))
                throw new InvalidDataException("A llama.cpp tool call did not contain a function name.");
            var arguments = ParseToolArguments(function.Arguments, function.Name);
            return new InferenceToolCall(function.Name, arguments, call.Id);
        }).ToArray();
    }

    private static JsonElement ParseToolArguments(JsonElement arguments, string functionName)
    {
        if (arguments.ValueKind is JsonValueKind.Object)
            return arguments.Clone();
        var argumentsText = arguments.ValueKind is JsonValueKind.String
            ? arguments.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(argumentsText))
            throw new InvalidDataException(
                $"llama.cpp tool call '{functionName}' did not contain JSON object arguments.");

        using var document = JsonDocument.Parse(argumentsText);
        if (document.RootElement.ValueKind is not JsonValueKind.Object)
            throw new InvalidDataException(
                $"llama.cpp tool call '{functionName}' arguments were not a JSON object.");
        return document.RootElement.Clone();
    }

    private sealed record OpenAiChatCompletionRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] IReadOnlyList<OpenAiChatMessage> Messages,
        [property: JsonPropertyName("temperature")] double Temperature,
        [property: JsonPropertyName("max_tokens")] int MaxTokens,
        [property: JsonPropertyName("top_p")] double TopP,
        [property: JsonPropertyName("stop")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        IReadOnlyList<string>? Stop,
        [property: JsonPropertyName("seed")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        int? Seed,
        [property: JsonPropertyName("frequency_penalty")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        double? FrequencyPenalty,
        [property: JsonPropertyName("presence_penalty")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        double? PresencePenalty,
        [property: JsonPropertyName("tools")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        IReadOnlyList<OpenAiTool>? Tools,
        [property: JsonPropertyName("response_format")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        OpenAiResponseFormat? ResponseFormat);

    private sealed record OpenAiChatMessage(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] string Content,
        [property: JsonPropertyName("tool_calls")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        IReadOnlyList<OpenAiToolCall>? ToolCalls,
        [property: JsonPropertyName("tool_call_id")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? ToolCallId,
        [property: JsonPropertyName("name")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Name);

    private sealed record OpenAiTool(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("function")] OpenAiFunction Function);

    private sealed record OpenAiFunction(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("description")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Description,
        [property: JsonPropertyName("parameters")] JsonElement Parameters);

    private sealed record OpenAiToolCall(
        [property: JsonPropertyName("id")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Id,
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("function")] OpenAiFunctionCall Function);

    private sealed record OpenAiFunctionCall(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("arguments")] string Arguments);

    private sealed record OpenAiResponseFormat(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("json_schema")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        OpenAiJsonSchema? JsonSchema = null);

    private sealed record OpenAiJsonSchema(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("description")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Description,
        [property: JsonPropertyName("schema")] JsonElement Schema,
        [property: JsonPropertyName("strict")] bool Strict = true);

    private sealed record OpenAiChatCompletionResponse(
        [property: JsonPropertyName("model")] string? Model,
        [property: JsonPropertyName("choices")] IReadOnlyList<OpenAiChoice>? Choices,
        [property: JsonPropertyName("usage")] OpenAiUsage? Usage);

    private sealed record OpenAiChoice(
        [property: JsonPropertyName("message")] OpenAiMessageResponse? Message);

    private sealed record OpenAiMessageResponse(
        [property: JsonPropertyName("content")] string? Content,
        [property: JsonPropertyName("tool_calls")] IReadOnlyList<OpenAiToolCallResponse>? ToolCalls);

    private sealed record OpenAiToolCallResponse(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("function")] OpenAiFunctionResponse? Function);

    private sealed record OpenAiFunctionResponse(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("arguments")] JsonElement Arguments);

    private sealed record OpenAiUsage(
        [property: JsonPropertyName("prompt_tokens")] int? PromptTokens,
        [property: JsonPropertyName("completion_tokens")] int? CompletionTokens);
}
