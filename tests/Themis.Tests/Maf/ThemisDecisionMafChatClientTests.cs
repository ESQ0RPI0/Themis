using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Maf;
using Themis.Maf.Extensions;
using Themis.Tests.Models;
using MafChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace Themis.Tests;

[TestClass]
public sealed class ThemisDecisionMafChatClientTests
{
    private const string ServiceKey = "decision-chat";
    private const string DecisionRequestJson =
        """{"state":{"ticket":"T-42"},"centralQuestion":"Is this urgent?","questions":{"urgent":{"type":"Noul","instructions":"Determine whether this ticket is urgent."}},"extras":{"application":{"caseId":"case-42"}}}""";
    private const string DecisionRequestJsonWithMafSystemMessages =
        """{"state":{"ticket":"T-42"},"centralQuestion":"Is this urgent?","questions":{"urgent":{"type":"Noul","instructions":"Determine whether this ticket is urgent."}},"extras":{"application":{"caseId":"case-42"},"maf":{"systemMessages":["Use the supplied policy."]}}}""";

    [TestMethod]
    public async Task GetResponseAsync_WhenDecisionRequestJsonIsProvided_ReturnsOriginalRequestAndDecision()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingDecisionInferenceProvider(
            static (_, _) => new NoulAnswer(0.8, 0.8, 0.9));
        services.AddThemisDecisionMaf(
            ServiceKey,
            configureServices: registrations =>
                registrations.AddSingleton<IDecisionInferenceProvider>(inferenceProvider));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredKeyedService<IChatClient>(ServiceKey);
        var chatOptions = new ChatOptions { ModelId = "decision-model" };

        var response = await client.GetResponseAsync(
            [new MafChatMessage(ChatRole.User, DecisionRequestJson)],
            chatOptions,
            CancellationToken.None);

        using var document = JsonDocument.Parse(response.Text);
        var request = document.RootElement.GetProperty("request");
        var decision = document.RootElement.GetProperty("decision");
        Assert.AreEqual("T-42", request.GetProperty("state").GetProperty("ticket").GetString());
        Assert.AreEqual("decision-model", response.ModelId);
        Assert.AreEqual("decision-model", decision.GetProperty("model").GetString());
        Assert.AreEqual(
            "noul",
            decision.GetProperty("answers").GetProperty("urgent").GetProperty("type").GetString());
    }

    [TestMethod]
    public async Task AddThemisDecisionMafWithProvider_WhenKeyedProviderIsConfigured_UsesItWithoutOnnxServices()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingDecisionInferenceProvider(
            static (_, _) => new NoulAnswer(0.8, 0.8, 0.9));
        services.AddThemisDecisionMafWithProvider(
            ServiceKey,
            new DecisionRouterOptions("decision-model")
            {
                RouteUnspecifiedRequestsToDefaultModel = true
            },
            providerKey: "ollama",
            configureServices: registrations =>
                registrations.AddKeyedSingleton<IDecisionInferenceProvider>("ollama", inferenceProvider));

        Assert.IsFalse(services.Any(static descriptor =>
            descriptor.ServiceType == typeof(IModelArtifactSource)));

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredKeyedService<IChatClient>(ServiceKey);
        var response = await client.GetResponseAsync(
            [new MafChatMessage(ChatRole.User, DecisionRequestJson)],
            new ChatOptions { ModelId = "decision-model" },
            CancellationToken.None);

        Assert.AreEqual(1, inferenceProvider.Requests.Count);
        Assert.AreEqual("decision-model", response.ModelId);
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenSystemMessagesAreProvided_AddsThemToExtrasAndPreservesCallerExtras()
    {
        var services = new ServiceCollection();
        var inferenceProvider = new RecordingDecisionInferenceProvider(
            static (_, _) => new NoulAnswer(0.8, 0.8, 0.9));
        services.AddThemisDecisionMaf(
            ServiceKey,
            configureServices: registrations =>
                registrations.AddSingleton<IDecisionInferenceProvider>(inferenceProvider));
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredKeyedService<IChatClient>(ServiceKey);

        var response = await client.GetResponseAsync(
            [
                new MafChatMessage(ChatRole.System, "Prefer customer safety."),
                new MafChatMessage(ChatRole.System, "Escalate uncertain cases."),
                new MafChatMessage(ChatRole.User, DecisionRequestJsonWithMafSystemMessages)
            ],
            cancellationToken: CancellationToken.None);

        var extras = inferenceProvider.Requests.Single().Extras.GetValueOrDefault();
        Assert.AreEqual("case-42", extras.GetProperty("application").GetProperty("caseId").GetString());
        var systemMessages = extras.GetProperty("maf").GetProperty("systemMessages");
        Assert.AreEqual(3, systemMessages.GetArrayLength());
        Assert.AreEqual("Use the supplied policy.", systemMessages[0].GetString());
        Assert.AreEqual("Prefer customer safety.", systemMessages[1].GetString());
        Assert.AreEqual("Escalate uncertain cases.", systemMessages[2].GetString());
        using var responseDocument = JsonDocument.Parse(response.Text);
        Assert.AreEqual(
            1,
            responseDocument.RootElement
                .GetProperty("request")
                .GetProperty("extras")
                .GetProperty("maf")
                .GetProperty("systemMessages")
                .GetArrayLength());
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenMoreThanOneMessageIsProvided_ThrowsNotSupportedException()
    {
        using var provider = CreateProvider();
        var client = provider.GetRequiredKeyedService<IChatClient>(ServiceKey);

        var exception = await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            client.GetResponseAsync(
                [
                    new MafChatMessage(ChatRole.User, DecisionRequestJson),
                    new MafChatMessage(ChatRole.User, DecisionRequestJson)
                ],
                cancellationToken: CancellationToken.None));

        StringAssert.Contains(exception.Message, "exactly one user message");
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenJsonIsMalformed_ThrowsJsonException()
    {
        using var provider = CreateProvider();
        var client = provider.GetRequiredKeyedService<IChatClient>(ServiceKey);

        await Assert.ThrowsAsync<JsonException>(() =>
            client.GetResponseAsync(
                [new MafChatMessage(ChatRole.User, "{")],
                cancellationToken: CancellationToken.None));
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenMessageIsNotFromUser_ThrowsNotSupportedException()
    {
        using var provider = CreateProvider();
        var client = provider.GetRequiredKeyedService<IChatClient>(ServiceKey);

        await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            client.GetResponseAsync(
                [new MafChatMessage(ChatRole.Assistant, DecisionRequestJson)],
                cancellationToken: CancellationToken.None));
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenToolCallsAreRequested_ThrowsNotSupportedException()
    {
        using var provider = CreateProvider();
        var client = provider.GetRequiredKeyedService<IChatClient>(ServiceKey);
        var tool = AIFunctionFactory.Create(static () => "ready", "status", "Returns the status.");

        var exception = await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            client.GetResponseAsync(
                [new MafChatMessage(ChatRole.User, DecisionRequestJson)],
                new ChatOptions { Tools = [tool] },
                CancellationToken.None));

        StringAssert.Contains(exception.Message, "does not support MAF function-calling");
    }

    [TestMethod]
    public async Task GetResponseAsync_WhenGenerationInstructionsAreProvided_ThrowsNotSupportedException()
    {
        using var provider = CreateProvider();
        var client = provider.GetRequiredKeyedService<IChatClient>(ServiceKey);

        await Assert.ThrowsExactlyAsync<NotSupportedException>(() =>
            client.GetResponseAsync(
                [new MafChatMessage(ChatRole.User, DecisionRequestJson)],
                new ChatOptions { Instructions = "Answer in plain English." },
                CancellationToken.None));
    }

    [TestMethod]
    public void GetStreamingResponseAsync_WhenCalled_ThrowsNotSupportedException()
    {
        using var provider = CreateProvider();
        var client = provider.GetRequiredKeyedService<IChatClient>(ServiceKey);

        var exception = Assert.ThrowsExactly<NotSupportedException>(() =>
            client.GetStreamingResponseAsync(
                [new MafChatMessage(ChatRole.User, DecisionRequestJson)],
                cancellationToken: CancellationToken.None));

        StringAssert.Contains(exception.Message, "does not support streaming");
    }

    [TestMethod]
    public void AddThemisDecisionMaf_WhenRegistered_RegistersOnlyTheKeyedDecisionClient()
    {
        var services = new ServiceCollection();
        services.AddThemisDecisionMaf(ServiceKey);

        var descriptors = services
            .Where(static descriptor => descriptor.ServiceType == typeof(IChatClient))
            .ToArray();

        Assert.AreEqual(1, descriptors.Length);
        Assert.IsTrue(descriptors[0].IsKeyedService);
        Assert.AreEqual(ServiceKey, descriptors[0].ServiceKey);
    }

    [TestMethod]
    public void AddThemisDecisionMaf_WhenKeyIsBlank_ThrowsArgumentException()
    {
        var services = new ServiceCollection();

        Assert.ThrowsExactly<ArgumentException>(() => services.AddThemisDecisionMaf(" "));
    }

    [TestMethod]
    public async Task RegisterThemisAsTool_WhenKeyedDecisionAgentIsRegistered_ExposesCallableFunction()
    {
        var services = new ServiceCollection();
        services.AddThemisDecisionAgent(
            ServiceKey,
            "pinned-model",
            configureServices: registrations =>
                registrations.AddSingleton<IDecisionInferenceProvider>(
                    new RecordingDecisionInferenceProvider(static (_, _) => new NoulAnswer(0.8, 0.8, 0.9))));
        services.RegisterThemisAsTool(ServiceKey, "evaluate_decision", "Evaluates one structured decision request.");
        using var provider = services.BuildServiceProvider();
        var tool = provider.GetRequiredKeyedService<AIFunction>(ServiceKey);
        var result = await tool.InvokeAsync(
            new AIFunctionArguments { ["requestJson"] = DecisionRequestJson },
            CancellationToken.None);
        if (result is not JsonElement response)
            throw new AssertFailedException(
                $"The MAF function returned {result?.GetType().FullName ?? "null"}, not JSON.");

        Assert.AreEqual("evaluate_decision", tool.Name);
        Assert.AreEqual("T-42", response.GetProperty("request").GetProperty("state").GetProperty("ticket").GetString());
        var decision = response.GetProperty("decision");
        Assert.AreEqual("pinned-model", decision.GetProperty("model").GetString());
        Assert.IsTrue(decision.GetProperty("answers").TryGetProperty("urgent", out _));
    }

    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();
        services.AddThemisDecisionMaf(
            ServiceKey,
            configureServices: registrations =>
                registrations.AddSingleton<IDecisionInferenceProvider>(
                    new RecordingDecisionInferenceProvider(static (_, _) => new NoulAnswer(0.8, 0.8, 0.9))));
        return services.BuildServiceProvider();
    }
}
