using Microsoft.Extensions.AI;
using Themis.Common.Interfaces;
using Themis.Common.Requests;
using Themis.Core;
using MafChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace Themis.Maf;

/// <summary>Maps JSON decision requests in MAF messages to typed Themis inference.</summary>
internal sealed class ThemisDecisionMafChatClient(
    ThemisDecisionRouter router,
    IJsonWrapper jsonWrapper,
    string? providerKey = null) : IChatClient
{
    private readonly ThemisDecisionRouter _router = router ?? throw new ArgumentNullException(nameof(router));
    private readonly IJsonWrapper _jsonWrapper = jsonWrapper ?? throw new ArgumentNullException(nameof(jsonWrapper));
    private readonly string? _providerKey = ValidateProviderKey(providerKey);

    /// <inheritdoc />
    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<MafChatMessage> chatMessages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chatMessages);
        ValidateOptions(options);

        MafChatMessage? userMessage = null;
        var systemMessages = new List<string>();
        foreach (var message in chatMessages)
        {
            if (message.Role == ChatRole.System)
            {
                if (message.Contents.Count != 1 || message.Contents[0] is not TextContent systemText)
                    throw new NotSupportedException(
                        "The Themis decision chat client accepts system messages with one text content item.");

                systemMessages.Add(systemText.Text);
                continue;
            }

            if (message.Role != ChatRole.User)
                throw new NotSupportedException(
                    $"The Themis decision chat client does not support messages with role '{message.Role.Value}'.");

            if (userMessage is not null)
                throw new NotSupportedException(
                    "The Themis decision chat client accepts exactly one user message containing a JSON DecisionRequest.");

            userMessage = message;
        }

        if (userMessage is null)
            throw new NotSupportedException(
                "The Themis decision chat client accepts exactly one user message containing a JSON DecisionRequest.");

        if (userMessage.Contents.Count != 1 || userMessage.Contents[0] is not TextContent textContent)
            throw new NotSupportedException(
                "The Themis decision chat client accepts one text content item containing a JSON DecisionRequest.");

        var parsedRequest = ThemisDecisionRequestJson.Deserialize(
            textContent.Text,
            _jsonWrapper,
            systemMessages);

        var routedRequest = string.IsNullOrWhiteSpace(options?.ModelId)
            ? parsedRequest.Request
            : parsedRequest.Request with { Model = options.ModelId };
        var decision = _providerKey is null
            ? await _router.PredictAsync(routedRequest, cancellationToken).ConfigureAwait(false)
            : await _router.PredictRoutedAsync(
                new RouteRequest(routedRequest, _providerKey),
                cancellationToken).ConfigureAwait(false);
        var responseJson = _jsonWrapper.Serialize(
            new ThemisDecisionChatResponse(parsedRequest.OriginalJson, decision));

        return new ChatResponse(new MafChatMessage(ChatRole.Assistant, responseJson))
        {
            ModelId = decision.Model,
            Usage = new UsageDetails
            {
                InputTokenCount = decision.Usage.InputTokens,
                OutputTokenCount = decision.Usage.OutputTokens
            }
        };
    }

    /// <inheritdoc />
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<MafChatMessage> chatMessages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chatMessages);
        throw new NotSupportedException(
            "The Themis decision chat client does not support streaming decision inference.");
    }

    /// <inheritdoc />
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        return serviceType == typeof(ThemisDecisionRouter) ? _router : null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private static void ValidateOptions(ChatOptions? options)
    {
        if (options is null)
            return;

        if (options.Tools is { Count: > 0 } ||
            options.ToolMode is not null and not NoneChatToolMode)
        {
            throw new NotSupportedException(
                "The Themis decision chat client does not support MAF function-calling options.");
        }

        if (options.ResponseFormat is not null and not ChatResponseFormatText)
            throw new NotSupportedException(
                "The Themis decision chat client always returns its structured decision response as JSON text.");

        if (!string.IsNullOrWhiteSpace(options.Instructions) ||
            options.Temperature is not null ||
            options.MaxOutputTokens is not null ||
            options.TopP is not null ||
            options.StopSequences is { Count: > 0 } ||
            options.Seed is not null ||
            options.FrequencyPenalty is not null ||
            options.PresencePenalty is not null)
        {
            throw new NotSupportedException(
                "The Themis decision chat client supports only ChatOptions.ModelId; generation instructions and sampling options do not apply to typed decision inference.");
        }
    }

    private static string? ValidateProviderKey(string? providerKey)
    {
        if (providerKey is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(providerKey);
        return providerKey;
    }

}
