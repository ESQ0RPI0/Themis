using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Core.Interfaces;
using Themis.Maf;
using Themis.Maf.Extensions;
using Themis.Tests.Models;

namespace Themis.Tests;

[TestClass]
public sealed class ThemisDecisionAIAgentTests
{
    private const string ServiceKey = "decision-agent";
    private const string DecisionRequestJson =
        """{"state":{"ticket":"T-42"},"centralQuestion":"Is this urgent?","questions":{"urgent":{"type":"Noul","instructions":"Determine whether this ticket is urgent."}},"extras":{"application":{"caseId":"case-42"}}}""";

    [TestMethod]
    public async Task RunAsync_WhenStructuredRequestIsProvided_ReturnsTypedDecision()
    {
        var inferenceProvider = new RecordingDecisionInferenceProvider(
            static (_, _) => new NoulAnswer(0.8, 0.8, 0.9));
        using var provider = CreateProvider(inferenceProvider);
        var agent = provider.GetRequiredKeyedService<AIAgent>(ServiceKey);

        var response = await agent.RunAsync(DecisionRequestJson, cancellationToken: CancellationToken.None);

        using var document = JsonDocument.Parse(response.Text);
        var request = document.RootElement.GetProperty("request");
        var decision = document.RootElement.GetProperty("decision");
        Assert.AreEqual("T-42", request.GetProperty("state").GetProperty("ticket").GetString());
        Assert.AreEqual("case-42", request.GetProperty("extras").GetProperty("application")
            .GetProperty("caseId").GetString());
        Assert.AreEqual("pinned-model", decision.GetProperty("model").GetString());
        Assert.AreEqual(
            "noul",
            decision.GetProperty("answers").GetProperty("urgent").GetProperty("type").GetString());
        Assert.AreEqual(ServiceKey, agent.Name);
        Assert.AreEqual(1, inferenceProvider.Requests.Count);
    }

    [TestMethod]
    public async Task RunStreamingAsync_WhenStructuredRequestIsProvided_EmitsOneCompleteResult()
    {
        var inferenceProvider = new RecordingDecisionInferenceProvider(
            static (_, _) => new NoulAnswer(0.8, 0.8, 0.9));
        using var provider = CreateProvider(inferenceProvider);
        var agent = provider.GetRequiredKeyedService<AIAgent>(ServiceKey);
        var updates = new List<AgentResponseUpdate>();

        await foreach (var update in agent.RunStreamingAsync(
                           DecisionRequestJson,
                           cancellationToken: CancellationToken.None))
        {
            updates.Add(update);
        }

        Assert.AreEqual(1, updates.Count);
        using var document = JsonDocument.Parse(updates[0].Text);
        Assert.AreEqual(
            "noul",
            document.RootElement.GetProperty("decision").GetProperty("answers")
                .GetProperty("urgent").GetProperty("type").GetString());
        Assert.AreEqual(1, inferenceProvider.Requests.Count);
    }

    [TestMethod]
    public async Task RunAsync_WhenMultipleMessagesAreProvided_ThrowsNotSupportedException()
    {
        var inferenceProvider = new RecordingDecisionInferenceProvider(
            static (_, _) => new NoulAnswer(0.8, 0.8, 0.9));
        using var provider = CreateProvider(inferenceProvider);
        var agent = provider.GetRequiredKeyedService<AIAgent>(ServiceKey);

        var exception = await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            agent.RunAsync(
                [
                    new ChatMessage(ChatRole.User, DecisionRequestJson),
                    new ChatMessage(ChatRole.Assistant, "Previous response.")
                ],
                cancellationToken: CancellationToken.None));

        StringAssert.Contains(exception.Message, "exactly one user message");
        Assert.AreEqual(0, inferenceProvider.Requests.Count);
    }

    [TestMethod]
    public async Task RunAsync_WhenRequestJsonIsMalformed_ThrowsJsonExceptionBeforeInference()
    {
        var inferenceProvider = new RecordingDecisionInferenceProvider(
            static (_, _) => new NoulAnswer(0.8, 0.8, 0.9));
        using var provider = CreateProvider(inferenceProvider);
        var agent = provider.GetRequiredKeyedService<AIAgent>(ServiceKey);

        await Assert.ThrowsAsync<JsonException>(() =>
            agent.RunAsync("{", cancellationToken: CancellationToken.None));

        Assert.AreEqual(0, inferenceProvider.Requests.Count);
    }

    [TestMethod]
    public async Task RunAsync_WhenRunOptionsAreProvided_ThrowsNotSupportedException()
    {
        var inferenceProvider = new RecordingDecisionInferenceProvider(
            static (_, _) => new NoulAnswer(0.8, 0.8, 0.9));
        using var provider = CreateProvider(inferenceProvider);
        var agent = provider.GetRequiredKeyedService<AIAgent>(ServiceKey);

        await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            agent.RunAsync(
                DecisionRequestJson,
                options: new AgentRunOptions(),
                cancellationToken: CancellationToken.None));

        Assert.AreEqual(0, inferenceProvider.Requests.Count);
    }

    [TestMethod]
    public async Task RunAsync_WhenProviderThrows_PropagatesOriginalException()
    {
        var providerException = new InvalidDataException("The provider rejected the request.");
        var inferenceProvider = new RecordingDecisionInferenceProvider(
            (_, _) => throw providerException);
        using var serviceProvider = CreateProvider(inferenceProvider);
        var agent = serviceProvider.GetRequiredKeyedService<AIAgent>(ServiceKey);

        var exception = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            agent.RunAsync(DecisionRequestJson, cancellationToken: CancellationToken.None));

        Assert.AreSame(providerException, exception);
    }

    [TestMethod]
    public async Task RunAsync_WhenCancellationIsRequested_PropagatesCancellation()
    {
        var inferenceProvider = new RecordingDecisionInferenceProvider(
            static (_, _) => new NoulAnswer(0.8, 0.8, 0.9));
        using var provider = CreateProvider(inferenceProvider);
        var agent = provider.GetRequiredKeyedService<AIAgent>(ServiceKey);
        using var cancellationSource = new CancellationTokenSource();
        cancellationSource.Cancel();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
            agent.RunAsync(DecisionRequestJson, cancellationToken: cancellationSource.Token));

        Assert.AreEqual(0, inferenceProvider.Requests.Count);
    }

    [TestMethod]
    public async Task SerializeSessionAsync_WhenStatelessSessionIsCreated_RoundTripsEmptyState()
    {
        var inferenceProvider = new RecordingDecisionInferenceProvider(
            static (_, _) => new NoulAnswer(0.8, 0.8, 0.9));
        using var provider = CreateProvider(inferenceProvider);
        var agent = provider.GetRequiredKeyedService<AIAgent>(ServiceKey);
        var session = await agent.CreateSessionAsync(CancellationToken.None);

        var serializedState = await agent.SerializeSessionAsync(session, cancellationToken: CancellationToken.None);
        var restoredSession = await agent.DeserializeSessionAsync(
            serializedState,
            cancellationToken: CancellationToken.None);

        Assert.AreEqual(JsonValueKind.Object, serializedState.ValueKind);
        Assert.AreEqual(0, serializedState.EnumerateObject().Count());
        Assert.IsNotNull(restoredSession);
    }

    [TestMethod]
    public void AddThemisDecisionAIAgent_WhenSameKeyIsUsed_RegistersAlongsideExistingIntegrations()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingDecisionInferenceProvider(
            static (_, _) => new NoulAnswer(0.8, 0.8, 0.9));
        Action<IServiceCollection> configureProvider = registrations =>
            registrations.AddSingleton<IDecisionInferenceProvider>(inferenceProvider);

        services.AddThemisDecisionMaf(ServiceKey, configureServices: configureProvider);
        services.AddThemisDecisionAIAgent(
            ServiceKey,
            "pinned-model",
            configureServices: configureProvider);
        services.RegisterThemisAsTool(ServiceKey, "evaluate_decision", "Evaluates one structured decision request.");

        using var provider = services.BuildServiceProvider();

        Assert.IsInstanceOfType<AIAgent>(provider.GetRequiredKeyedService<AIAgent>(ServiceKey));
        Assert.IsInstanceOfType<IChatClient>(provider.GetRequiredKeyedService<IChatClient>(ServiceKey));
        Assert.IsInstanceOfType<AIFunction>(provider.GetRequiredKeyedService<AIFunction>(ServiceKey));
        Assert.IsInstanceOfType<IThemisDecisionAgent>(
            provider.GetRequiredKeyedService<IThemisDecisionAgent>(ServiceKey));
    }

    private static ServiceProvider CreateProvider(RecordingDecisionInferenceProvider inferenceProvider)
    {
        var services = new ServiceCollection();
        services.AddThemisDecisionAIAgent(
            ServiceKey,
            "pinned-model",
            configureServices: registrations =>
                registrations.AddSingleton<IDecisionInferenceProvider>(inferenceProvider));
        return services.BuildServiceProvider();
    }
}
