using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Grpc.Net.Client;
using Grpc.Net.ClientFactory;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Inference.Remote.Grpc;
using GrpcV1 = Themis.Inference.Remote.Grpc.V1;

namespace Themis.Tests;

[TestClass]
public sealed class ThemisDecisionInferenceGrpcServiceTests
{
    [TestMethod]
    public async Task Infer_WhenUsingDefaultGrpcContract_RoundTripsDecisionData()
    {
        var recorder = new RecordingDecisionInferenceProvider();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddGrpc();
        builder.Services.AddSingleton<IDecisionInferenceProvider>(recorder);
        builder.Services.AddThemisRemoteGrpcDecisionInferenceServer(provider =>
            new ThemisDecisionRouter(
                provider.GetRequiredService<IDecisionInferenceProvider>(),
                new DecisionRouterOptions("grpc-test-model")
                {
                    RouteUnspecifiedRequestsToDefaultModel = true
                }));
        await using var application = builder.Build();
        application.MapGrpcService<ThemisDecisionInferenceGrpcService>();
        await application.StartAsync();

        var testServer = application.GetTestServer();
        var services = new ServiceCollection();
        services.AddThemisRemoteGrpcDecisionInference(_ =>
            new GrpcClientFactoryOptions { Address = testServer.BaseAddress })
            .ConfigureChannel(options => options.HttpHandler = testServer.CreateHandler());
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();
        var request = CreateRequest();

        var response = await provider.InferAsync(request, "grpc-test-model", CancellationToken.None);

        var receivedRequest = recorder.Request
            ?? throw new AssertFailedException("The gRPC service did not invoke the decision provider.");
        Assert.AreEqual("grpc-test-model", recorder.Model);
        Assert.AreEqual(
            """{"large":9007199254740993,"nested":[true,"value"]}""",
            receivedRequest.State.GetRawText());
        Assert.AreEqual(request.CentralQuestion, receivedRequest.CentralQuestion);
        Assert.AreEqual(3, receivedRequest.Questions.Count);
        Assert.AreEqual("triage", receivedRequest.Task);
        Assert.AreEqual("en", receivedRequest.Language);
        Assert.AreEqual(
            """{"labels":["approve","reject"]}""",
            receivedRequest.Questions["decision"].Criteria.GetRawText());
        Assert.AreEqual(
            """{"themis":{"currentResults":{"prior":"choice"}}}""",
            receivedRequest.Extras?.GetRawText());
        Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["decision"]);
        Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["severity"]);
        Assert.IsInstanceOfType<NoulAnswer>(response.Answers["urgent"]);
        Assert.AreEqual("grpc-test-model", response.Model);
        Assert.AreEqual("grpc-test-model", response.Routing?.Model);
        Assert.AreEqual(4, response.Usage.OutputTokens);
        Assert.AreEqual(
            """{"source":"test"}""",
            response.Answers["decision"].Extras?.GetRawText());
    }

    [TestMethod]
    public async Task AddThemisRemoteGrpcDecisionInference_WhenKeyed_ResolvesConfiguredClient()
    {
        var recorder = new RecordingDecisionInferenceProvider();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddGrpc();
        builder.Services.AddThemisRemoteGrpcDecisionInferenceServer(_ => recorder);
        await using var application = builder.Build();
        application.MapGrpcService<ThemisDecisionInferenceGrpcService>();
        await application.StartAsync();

        var testServer = application.GetTestServer();
        var services = new ServiceCollection();
        services.AddThemisRemoteGrpcDecisionInference(
            "secondary",
            options => options.Address = testServer.BaseAddress)
            .ConfigureChannel(options => options.HttpHandler = testServer.CreateHandler());
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredKeyedService<IDecisionInferenceProvider>("secondary");

        var response = await provider.InferAsync(CreateRequest(), "grpc-test-model", CancellationToken.None);

        Assert.AreEqual("grpc-test-model", recorder.Model);
        Assert.AreEqual("grpc-test-model", response.Model);
    }

    [TestMethod]
    public async Task InferRouted_WhenProviderKeyIsConfigured_UsesKeyedProvider()
    {
        var recorder = new RecordingDecisionInferenceProvider();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddGrpc();
        builder.Services.AddThemisRemoteGrpcDecisionInferenceServer(
            "secondary",
            _ => recorder);
        await using var application = builder.Build();
        application.MapGrpcService<ThemisDecisionInferenceGrpcService>();
        await application.StartAsync();

        var testServer = application.GetTestServer();
        using var channel = GrpcChannel.ForAddress(
            testServer.BaseAddress,
            new GrpcChannelOptions { HttpHandler = testServer.CreateHandler() });
        var client = new GrpcV1.ThemisDecisionInference.ThemisDecisionInferenceClient(channel);
        var response = await client.InferRoutedAsync(
            new GrpcV1.RoutedDecisionInferenceRequest
            {
                Request = new GrpcV1.DecisionInferenceRequest
                {
                    Model = "grpc-test-model",
                    StateJson = "{}",
                    CentralQuestion = "Choose a response.",
                    Questions =
                    {
                        ["decision"] = new GrpcV1.DecisionQuestion
                        {
                            Type = GrpcV1.DecisionQuestionType.Choice,
                            Instructions = "Choose a decision."
                        }
                    }
                },
                ProviderKey = "secondary"
            },
            cancellationToken: CancellationToken.None);

        Assert.AreEqual("grpc-test-model", recorder.Model);
        Assert.AreEqual("secondary", response.Routing.ProviderKey);
        Assert.AreEqual("grpc-test-model", response.Routing.Model);
    }

    private static DecisionRequest CreateRequest() =>
        new(
            ParseJson("""{"large":9007199254740993,"nested":[true,"value"]}"""),
            "Choose a response.",
            new Dictionary<string, QuestionDefinition>
            {
                ["decision"] = new(
                    QuestionType.Choice,
                    "Choose a decision.",
                    ParseJson("""{"labels":["approve","reject"]}""")),
                ["severity"] = new(
                    QuestionType.Score,
                    "Score severity.",
                    ParseJson("""{"legend":["low","medium","high"]}""")),
                ["urgent"] = new(QuestionType.Noul, "Is this urgent?")
            },
            task: "triage",
            lang: "en",
            extras: ParseJson("""{"themis":{"currentResults":{"prior":"choice"}}}"""));

    private static JsonElement ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private sealed class RecordingDecisionInferenceProvider : IDecisionInferenceProvider
    {
        public DecisionRequest? Request { get; private set; }

        public string? Model { get; private set; }

        public Task<DecisionResponse> InferAsync(
            DecisionRequest request,
            string model,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Request = request;
            Model = model;
            var answers = request.Questions.ToDictionary(
                static item => item.Key,
                static item => item.Value.Type switch
                {
                    QuestionType.Choice => (DecisionAnswer)new ChoiceAnswer(
                        "approve",
                        new Dictionary<string, double>
                        {
                            ["approve"] = 0.8,
                            ["reject"] = 0.2
                        },
                        0.8)
                    {
                        Extras = ParseJson("""{"source":"test"}""")
                    },
                    QuestionType.Score => new ScoreAnswer(
                        2,
                        1.5,
                        new Dictionary<string, double>
                        {
                            ["low"] = 0.2,
                            ["medium"] = 0.3,
                            ["high"] = 0.5
                        },
                        ["low", "medium", "high"],
                        0.5),
                    QuestionType.Noul => new NoulAnswer(0.82, 0.82, 0.82),
                    _ => throw new InvalidDataException($"Unsupported test question type '{item.Value.Type}'.")
                },
                StringComparer.Ordinal);

            return Task.FromResult(new DecisionResponse(
                answers,
                model,
                new DecisionUsage(12, answers.Count, OutputTokens: 4)));
        }
    }
}
