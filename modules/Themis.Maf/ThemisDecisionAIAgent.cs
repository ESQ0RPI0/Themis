using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Themis.Common.Interfaces;

namespace Themis.Maf;

/// <summary>Exposes typed Themis decision inference through the native Agent Framework contract.</summary>
internal sealed class ThemisDecisionAIAgent(
    IThemisDecisionAgent decisionAgent,
    IJsonWrapper jsonWrapper,
    string name) : AIAgent
{
    private readonly IThemisDecisionAgent _decisionAgent =
        decisionAgent ?? throw new ArgumentNullException(nameof(decisionAgent));
    private readonly IJsonWrapper _jsonWrapper =
        jsonWrapper ?? throw new ArgumentNullException(nameof(jsonWrapper));

    /// <inheritdoc />
    public override string Name { get; } = string.IsNullOrWhiteSpace(name)
        ? throw new ArgumentException("An agent name is required.", nameof(name))
        : name;

    /// <inheritdoc />
    public override string Description =>
        "Evaluates one structured Themis decision request and returns its typed decision as JSON.";

    /// <inheritdoc />
    protected override async Task<AgentResponse> RunCoreAsync(
        IEnumerable<ChatMessage> messages,
        AgentSession? session = null,
        AgentRunOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ValidateOptions(options);

        var requestJson = ReadRequestJson(messages);
        var payload = ThemisDecisionRequestJson.Deserialize(requestJson, _jsonWrapper);
        var decision = await _decisionAgent.RunAsync(payload.Request, cancellationToken)
            .ConfigureAwait(false);
        var responseJson = _jsonWrapper.Serialize(
            new ThemisDecisionChatResponse(payload.OriginalJson, decision));

        return new AgentResponse(new ChatMessage(ChatRole.Assistant, responseJson));
    }

    /// <inheritdoc />
    protected override async IAsyncEnumerable<AgentResponseUpdate> RunCoreStreamingAsync(
        IEnumerable<ChatMessage> messages,
        AgentSession? session = null,
        AgentRunOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await RunCoreAsync(messages, session, options, cancellationToken)
            .ConfigureAwait(false);
        yield return new AgentResponseUpdate(ChatRole.Assistant, response.Text);
    }

    /// <inheritdoc />
    protected override ValueTask<AgentSession> CreateSessionCoreAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<AgentSession>(new ThemisDecisionAgentSession());
    }

    /// <inheritdoc />
    protected override ValueTask<JsonElement> SerializeSessionCoreAsync(
        AgentSession session,
        JsonSerializerOptions? jsonSerializerOptions = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();
        if (session is not ThemisDecisionAgentSession)
            throw new ArgumentException("The session was not created by this agent.", nameof(session));

        using var document = JsonDocument.Parse(
            _jsonWrapper.Serialize(new Dictionary<string, string>()));
        return ValueTask.FromResult(document.RootElement.Clone());
    }

    /// <inheritdoc />
    protected override ValueTask<AgentSession> DeserializeSessionCoreAsync(
        JsonElement serializedState,
        JsonSerializerOptions? jsonSerializerOptions = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (serializedState.ValueKind is not JsonValueKind.Object ||
            serializedState.EnumerateObject().Any())
        {
            throw new JsonException("The decision agent session state must be an empty JSON object.");
        }

        return ValueTask.FromResult<AgentSession>(new ThemisDecisionAgentSession());
    }

    private static string ReadRequestJson(IEnumerable<ChatMessage> messages)
    {
        var input = messages.ToArray();
        if (input.Length != 1)
            throw new NotSupportedException(
                "The Themis decision agent accepts exactly one user message containing a JSON DecisionRequest.");

        var message = input[0];
        if (message.Role != ChatRole.User)
            throw new NotSupportedException(
                $"The Themis decision agent does not support messages with role '{message.Role.Value}'.");

        if (message.Contents.Count != 1 || message.Contents[0] is not TextContent textContent)
            throw new NotSupportedException(
                "The Themis decision agent accepts one text message containing a JSON DecisionRequest.");

        return textContent.Text;
    }

    private static void ValidateOptions(AgentRunOptions? options)
    {
        if (options is not null)
            throw new NotSupportedException(
                "The Themis decision agent does not support AgentRunOptions; model selection is part of the JSON DecisionRequest.");
    }

    private sealed class ThemisDecisionAgentSession : AgentSession
    {
    }
}
