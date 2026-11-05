using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Remote.Rpc;

namespace Themis.Tests;

[TestClass]
public sealed class RemoteRpcDecisionInferenceProviderTests
{
    [TestMethod]
    public async Task InferAsync_WhenProtocolReturnsDecision_ReturnsResponseWithLatency()
    {
        DecisionRequest? receivedRequest = null;
        string? receivedModel = null;
        var protocol = new FixtureProtocol(async (request, model, cancellationToken) =>
        {
            receivedRequest = request;
            receivedModel = model;
            await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken);
            return CreateResponse(model, request.Questions.Count);
        });
        var provider = new RemoteRpcDecisionInferenceProvider(protocol);
        var request = CreateRequest();

        var response = await provider.InferAsync(request, "rpc-model", CancellationToken.None);

        Assert.AreSame(request, receivedRequest);
        Assert.AreEqual("rpc-model", receivedModel);
        Assert.AreEqual("rpc-model", response.Model);
        Assert.IsTrue(response.Usage.LatencyMilliseconds >= 20);
    }

    [TestMethod]
    public async Task InferAsync_WhenProviderIsKeyed_UsesKeyedProtocol()
    {
        var services = new ServiceCollection();
        services.AddThemisRemoteRpcDecisionInference<FixtureProtocol>("secondary");
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredKeyedService<Themis.Core.Interfaces.IDecisionInferenceProvider>(
            "secondary");

        var response = await provider.InferAsync(CreateRequest(), "keyed-model", CancellationToken.None);

        Assert.AreEqual("keyed-model", response.Model);
    }

    [TestMethod]
    public async Task AddThemisRemoteRpcDecisionInference_WhenRegistered_ResolvesProvider()
    {
        var services = new ServiceCollection();
        services.AddThemisRemoteRpcDecisionInference<FixtureProtocol>();
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredService<Themis.Core.Interfaces.IDecisionInferenceProvider>();

        var response = await provider.InferAsync(CreateRequest(), "rpc-model", CancellationToken.None);

        Assert.AreEqual("rpc-model", response.Model);
    }

    [TestMethod]
    public async Task InferAsync_WhenProtocolFails_PropagatesOriginalException()
    {
        var failure = new InvalidOperationException("RPC failed.");
        var provider = new RemoteRpcDecisionInferenceProvider(
            new FixtureProtocol((_, _, _) => Task.FromException<DecisionResponse>(failure)));

        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => provider.InferAsync(CreateRequest(), "rpc-model", CancellationToken.None));

        Assert.AreSame(failure, exception);
    }

    [TestMethod]
    public async Task InferAsync_WhenCallerCancels_PropagatesCancellationToProtocol()
    {
        var requestStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var protocol = new FixtureProtocol(async (_, _, cancellationToken) =>
        {
            requestStarted.TrySetResult(true);
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return CreateResponse("rpc-model", 1);
        });
        var provider = new RemoteRpcDecisionInferenceProvider(protocol);
        using var cancellationSource = new CancellationTokenSource();

        var inference = provider.InferAsync(CreateRequest(), "rpc-model", cancellationSource.Token);
        await requestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        cancellationSource.Cancel();

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => inference);
    }

    private static DecisionRequest CreateRequest() =>
        new(
            JsonSerializer.SerializeToElement(new { account = "A-17" }),
            "Choose a response.",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(QuestionType.Noul, "Is this urgent?")
            });

    private static DecisionResponse CreateResponse(string model, int questionCount) =>
        new(
            new Dictionary<string, DecisionAnswer>(),
            model,
            new DecisionUsage(0, questionCount));

    private sealed class FixtureProtocol(
        Func<DecisionRequest, string, CancellationToken, Task<DecisionResponse>> invoke) :
        IRemoteDecisionRpcProtocol
    {
        public FixtureProtocol() : this((request, model, _) =>
            Task.FromResult(CreateResponse(model, request.Questions.Count)))
        {
        }

        public Task<DecisionResponse> InvokeAsync(
            DecisionRequest request,
            string model,
            CancellationToken cancellationToken = default) =>
            invoke(request, model, cancellationToken);
    }
}
