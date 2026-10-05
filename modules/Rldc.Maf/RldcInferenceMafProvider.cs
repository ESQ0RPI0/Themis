using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Rldc.Common;
using Rldc.Common.Requests;
using Rldc.Core.Interfaces;
using MafChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace Rldc.Maf;

/// <summary>Uses the configured Rldc conversational provider as a MAF backend.</summary>
internal sealed class RldcInferenceMafProvider(
    IInferenceProvider provider,
    IOptions<RldcMafOptions> options) : IRldcMafProvider
{
    private readonly IInferenceProvider _provider = provider ?? throw new ArgumentNullException(nameof(provider));
    private readonly RldcMafOptions _options = options?.Value ?? throw new ArgumentNullException(nameof(options));

    /// <inheritdoc />
    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<MafChatMessage> messages,
        ChatOptions? options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var source = messages.ToArray();
        var request = new InferenceRequest(
            _options.Model,
            source.Select(message => new Common.ChatMessage(
                message.Role.Value,
                message.Text ?? string.Empty)).ToArray(),
            new InferenceOptions(
                options?.Temperature ?? _options.Temperature,
                options?.MaxOutputTokens ?? _options.MaxOutputTokens,
                options?.TopP ?? _options.TopP));
        var response = await _provider.CompleteAsync(request, cancellationToken).ConfigureAwait(false);
        var assistant = new MafChatMessage(ChatRole.Assistant, response.Text);
        return new ChatResponse(assistant)
        {
            ModelId = response.Model,
            Usage = response.Usage is null
                ? null
                : new UsageDetails
                {
                    InputTokenCount = response.Usage.PromptTokens,
                    OutputTokenCount = response.Usage.CompletionTokens
                }
        };
    }
}
