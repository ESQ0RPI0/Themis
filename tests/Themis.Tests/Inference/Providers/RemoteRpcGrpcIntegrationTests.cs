using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Inference.Remote.Rpc;
using Themis.Tests.Inference.RemoteRpc;

namespace Themis.Tests;

[TestClass]
public sealed class RemoteRpcGrpcIntegrationTests
{
    [TestMethod]
    public async Task InferAsync_WhenUsingGrpcProtocol_MapsRemoteDecision()
    {
        var recorder = new RequestRecorder();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddGrpc();
        builder.Services.AddSingleton(recorder);
        await using var application = builder.Build();
        application.MapGrpcService<GrpcDecisionInferenceService>();
        await application.StartAsync();
        var testServer = application.GetTestServer();
        using var channel = GrpcChannel.ForAddress(
            testServer.BaseAddress,
            new GrpcChannelOptions { HttpHandler = testServer.CreateHandler() });
        var grpcClient = new DecisionInferenceService.DecisionInferenceServiceClient(channel);
        var services = new ServiceCollection();
        services.AddSingleton(grpcClient);
        services.AddThemisRemoteRpcDecisionInference<GrpcDecisionRpcProtocol>();
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();
        var request = new DecisionRequest(
            System.Text.Json.JsonSerializer.SerializeToElement(new { account = "A-17" }),
            "Choose a response.",
            new Dictionary<string, QuestionDefinition>
            {
                ["urgent"] = new(QuestionType.Noul, "Is this urgent?")
            });

        var response = await provider.InferAsync(request, "grpc-test-model", CancellationToken.None);

        Assert.AreEqual("grpc-test-model", recorder.Model);
        Assert.AreEqual(1, recorder.QuestionCount);
        Assert.AreEqual("grpc-test-model", response.Model);
        Assert.AreEqual(0.82d, ((NoulAnswer)response.Answers["urgent"]).Probability, 0.0001);
    }

    private sealed class RequestRecorder
    {
        public string? Model { get; set; }

        public int QuestionCount { get; set; }
    }

    private sealed class GrpcDecisionInferenceService(RequestRecorder recorder) :
        DecisionInferenceService.DecisionInferenceServiceBase
    {
        public override Task<DecisionInferenceResponse> Infer(
            DecisionInferenceRequest request,
            ServerCallContext context)
        {
            recorder.Model = request.Model;
            recorder.QuestionCount = request.QuestionCount;
            return Task.FromResult(new DecisionInferenceResponse
            {
                Model = request.Model,
                NoulProbability = 0.82
            });
        }
    }

    private sealed class GrpcDecisionRpcProtocol(
        DecisionInferenceService.DecisionInferenceServiceClient client) : IRemoteDecisionRpcProtocol
    {
        public async Task<DecisionResponse> InvokeAsync(
            DecisionRequest request,
            string model,
            CancellationToken cancellationToken = default)
        {
            var grpcResponse = await client.InferAsync(
                new DecisionInferenceRequest
                {
                    Model = model,
                    QuestionCount = request.Questions.Count
                },
                cancellationToken: cancellationToken).ResponseAsync.ConfigureAwait(false);
            var answers = new Dictionary<string, DecisionAnswer>();
            foreach (var questionId in request.Questions.Keys)
            {
                answers[questionId] = new NoulAnswer(
                    grpcResponse.NoulProbability,
                    grpcResponse.NoulProbability,
                    Math.Max(grpcResponse.NoulProbability, 1 - grpcResponse.NoulProbability));
            }

            return new DecisionResponse(
                answers,
                grpcResponse.Model,
                new DecisionUsage(0, request.Questions.Count));
        }
    }
}
