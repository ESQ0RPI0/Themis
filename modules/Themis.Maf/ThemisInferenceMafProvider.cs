using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using MafChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace Themis.Maf;

/// <summary>Uses the configured Themis conversational provider as a MAF backend.</summary>
internal sealed class ThemisInferenceMafProvider(
    IInferenceProvider provider,
    IOptions<ThemisMafOptions> options,
    ILogger<ThemisInferenceMafProvider>? logger = null) : IThemisMafProvider
{
    private readonly IInferenceProvider _provider = provider ?? throw new ArgumentNullException(nameof(provider));
    private readonly ThemisMafOptions _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
    private readonly ILogger<ThemisInferenceMafProvider> _logger =
        logger ?? NullLogger<ThemisInferenceMafProvider>.Instance;

    /// <inheritdoc />
    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<MafChatMessage> messages,
        ChatOptions? options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var request = CreateRequest(messages, options);
        if (_logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug(
                "Forwarding MAF chat request to {ModelId} with {MessageCount} messages and {ToolCount} tools",
                request.Model,
                request.Messages.Count,
                request.Tools?.Count ?? 0);
        var response = await _provider.CompleteAsync(request, cancellationToken).ConfigureAwait(false);
        if (_logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug(
                "Completed MAF chat request through {ModelId} with {ToolCallCount} tool calls",
                response.Model,
                response.ToolCalls?.Count ?? 0);
        return ToChatResponse(response);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<MafChatMessage> messages,
        ChatOptions? options,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (!_options.EnableStreaming)
        {
            var response = await GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
            foreach (var update in response.ToChatResponseUpdates())
                yield return update;
            yield break;
        }

        if (!_provider.Capabilities.SupportsStreaming)
            throw new NotSupportedException(
                $"Streaming is enabled, but inference provider '{_provider.GetType().Name}' does not support it.");

        var request = CreateRequest(messages, options);
        if (_logger.IsEnabled(LogLevel.Debug))
            _logger.LogDebug(
                "Starting MAF chat stream through {ModelId} with {MessageCount} messages and {ToolCount} tools",
                request.Model,
                request.Messages.Count,
                request.Tools?.Count ?? 0);
        await foreach (var providerUpdate in _provider.StreamAsync(request, cancellationToken)
            .ConfigureAwait(false))
        {
            var contents = new List<AIContent>();
            if (!string.IsNullOrEmpty(providerUpdate.Text))
                contents.Add(new TextContent(providerUpdate.Text));
            if (providerUpdate.ToolCalls is not null)
                contents.AddRange(providerUpdate.ToolCalls.Select(ToFunctionCallContent));
            if (contents.Count == 0 && !providerUpdate.IsFinal && providerUpdate.Usage is null)
                continue;

            var update = new ChatResponseUpdate(ChatRole.Assistant, contents)
            {
                ModelId = providerUpdate.Model ?? request.Model
            };
            if (providerUpdate.Usage is not null)
            {
                update.AdditionalProperties = new AdditionalPropertiesDictionary
                {
                    ["rldc.usage"] = ToUsageDetails(providerUpdate.Usage)
                };
            }
            yield return update;
        }
    }

    private InferenceRequest CreateRequest(IEnumerable<MafChatMessage> messages, ChatOptions? options)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var source = messages.SelectMany(ToInferenceMessages).ToArray();
        var tools = CreateTools(options);
        var responseFormat = CreateResponseFormat(options?.ResponseFormat);
        return new InferenceRequest(
            string.IsNullOrWhiteSpace(options?.ModelId) ? _options.Model : options.ModelId,
            source,
            new InferenceOptions(
                options?.Temperature ?? _options.Temperature,
                options?.MaxOutputTokens ?? _options.MaxOutputTokens,
                options?.TopP ?? _options.TopP,
                options?.StopSequences?.ToArray() ?? _options.StopSequences,
                options?.Seed ?? _options.Seed,
                options?.FrequencyPenalty,
                options?.PresencePenalty),
            tools,
            responseFormat);
    }

    private static IEnumerable<Common.ChatMessage> ToInferenceMessages(MafChatMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var unsupportedContent = message.Contents.FirstOrDefault(content =>
            content is not TextContent and not FunctionCallContent and not FunctionResultContent);
        if (unsupportedContent is not null)
            throw new NotSupportedException(
                $"Themis.Maf cannot map chat content of type '{unsupportedContent.GetType().Name}'.");

        var results = message.Contents.OfType<FunctionResultContent>().ToArray();
        var calls = message.Contents.OfType<FunctionCallContent>()
            .Select(static call => new InferenceToolCall(
                call.Name,
                JsonSerializer.SerializeToElement(call.Arguments),
                call.CallId))
            .ToArray();

        if (results.Length > 1)
        {
            if (calls.Length > 0 || !string.IsNullOrEmpty(message.Text))
            {
                yield return new Common.ChatMessage(
                    message.Role.Value,
                    message.Text ?? string.Empty)
                {
                    ToolCalls = calls.Length == 0 ? null : calls
                };
            }

            foreach (var functionResult in results)
            {
                yield return new Common.ChatMessage(
                    message.Role.Value,
                    JsonSerializer.Serialize(functionResult.Result))
                {
                    ToolCallId = functionResult.CallId,
                    ToolName = message.AuthorName
                };
            }

            yield break;
        }

        var result = results.SingleOrDefault();
        yield return new Common.ChatMessage(
            message.Role.Value,
            result is null ? message.Text ?? string.Empty : JsonSerializer.Serialize(result.Result))
        {
            ToolCalls = calls.Length == 0 ? null : calls,
            ToolCallId = result?.CallId,
            ToolName = message.AuthorName
        };
    }

    private InferenceTool[]? CreateTools(ChatOptions? options)
    {
        if (options?.ToolMode is { } toolMode &&
            toolMode is not AutoChatToolMode and not NoneChatToolMode)
        {
            throw new NotSupportedException(
                $"Themis.Maf does not support tool mode '{toolMode.GetType().Name}'. Use ChatToolMode.Auto or ChatToolMode.None.");
        }

        if (options?.ToolMode is NoneChatToolMode || options?.Tools is not { Count: > 0 } configuredTools)
            return null;
        if (!_options.EnableToolCalls)
            throw new NotSupportedException(
                "Tool calls were requested, but ThemisMafOptions.EnableToolCalls is disabled.");
        if (!_provider.Capabilities.SupportsTools)
            throw new NotSupportedException(
                $"Tool calls were requested, but inference provider '{_provider.GetType().Name}' does not support them.");

        return configuredTools.Select(static tool =>
        {
            if (tool is not AIFunctionDeclaration declaration)
                throw new NotSupportedException(
                    $"Themis.Maf can expose only function-declaration tools; '{tool.GetType().Name}' is unsupported.");
            return new InferenceTool(
                declaration.Name,
                declaration.Description,
                declaration.JsonSchema.Clone());
        }).ToArray();
    }

    private InferenceResponseFormat? CreateResponseFormat(ChatResponseFormat? responseFormat)
    {
        if (responseFormat is null or ChatResponseFormatText)
            return null;
        if (responseFormat is not ChatResponseFormatJson jsonFormat)
            throw new NotSupportedException(
                $"Themis.Maf does not support response format '{responseFormat.GetType().Name}'.");
        if (!_options.EnableStructuredOutput)
            throw new NotSupportedException(
                "Structured output was requested, but ThemisMafOptions.EnableStructuredOutput is disabled.");
        if (!_provider.Capabilities.SupportsStructuredOutput)
            throw new NotSupportedException(
                $"Structured output was requested, but inference provider '{_provider.GetType().Name}' does not support it.");

        return new InferenceResponseFormat(
            jsonFormat.Schema?.Clone(),
            jsonFormat.SchemaName,
            jsonFormat.SchemaDescription);
    }

    private static ChatResponse ToChatResponse(InferenceResponse response)
    {
        var contents = new List<AIContent>();
        if (!string.IsNullOrEmpty(response.Text))
            contents.Add(new TextContent(response.Text));
        if (response.ToolCalls is not null)
            contents.AddRange(response.ToolCalls.Select(ToFunctionCallContent));
        var assistant = contents.Count == 0
            ? new MafChatMessage(ChatRole.Assistant, response.Text)
            : new MafChatMessage(ChatRole.Assistant, contents);
        return new ChatResponse(assistant)
        {
            ModelId = response.Model,
            Usage = ToUsageDetails(response.Usage)
        };
    }

    private static UsageDetails? ToUsageDetails(TokenUsage? usage) =>
        usage is null
            ? null
            : new UsageDetails
            {
                InputTokenCount = usage.PromptTokens,
                OutputTokenCount = usage.CompletionTokens
            };

    private static FunctionCallContent ToFunctionCallContent(InferenceToolCall call)
    {
        var arguments = JsonSerializer.Deserialize<Dictionary<string, object?>>(
            call.Arguments.GetRawText()) ?? [];
        return new FunctionCallContent(
            call.CallId ?? Guid.NewGuid().ToString("N"),
            call.Name,
            arguments);
    }
}
