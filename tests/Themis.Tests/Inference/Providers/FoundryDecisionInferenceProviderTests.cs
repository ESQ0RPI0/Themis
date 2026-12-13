using System.Text.Json;
using Microsoft.Extensions.AI;
using Azure.Core;
using Microsoft.Extensions.DependencyInjection;
using Themis;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Exceptions;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Inference.Foundry;
using Themis.Inference.Foundry.Providers;
using Themis.Maf.Extensions;
using DecisionRequest = Themis.Common.Requests.DecisionRequest;

namespace Themis.Tests;

[TestClass]
public sealed class FoundryDecisionInferenceProviderTests
{
    [TestMethod]
    public async Task InferAsync_WhenAllQuestionTypesAreReturned_MapsAnswersAndRequestSchema()
    {
        var client = new FakeFoundryResponsesClient("""
            {
              "answers": {
                "channel": {
                  "type": "choice",
                  "choice": "email",
                  "probabilities": { "email": 0.75, "phone": 0.25 }
                },
                "urgency": {
                  "type": "score",
                  "probabilities": { "low": 0.2, "medium": 0.3, "high": 0.5 }
                },
                "callback": {
                  "type": "noul",
                  "probability": 0.8
                }
              }
            }
            """);
        var provider = new FoundryDecisionInferenceProvider(client);

        var response = await provider.InferAsync(CreateRequest(), "decision-model", CancellationToken.None);

        Assert.AreEqual("foundry-model", response.Model);
        Assert.AreEqual(3, response.Answers.Count);
        Assert.AreEqual(31, response.Usage.InputTokens);
        Assert.AreEqual(7, response.Usage.OutputTokens);
        var choice = (ChoiceAnswer)response.Answers["channel"];
        Assert.AreEqual("email", choice.Choice);
        Assert.AreEqual(0.75, choice.Confidence);
        var score = (ScoreAnswer)response.Answers["urgency"];
        Assert.AreEqual(2d, score.Score);
        Assert.AreEqual(1.3, score.ExpectedScore, 0.0001);
        Assert.AreEqual(0.5, score.Confidence);
        var noul = (NoulAnswer)response.Answers["callback"];
        Assert.AreEqual(0.8, noul.Noul);
        Assert.AreEqual(0.8, noul.Probability);
        Assert.AreEqual(0.8, noul.Confidence);

        using var request = JsonDocument.Parse(client.RequestJson
            ?? throw new InvalidOperationException("Foundry request JSON was not captured."));
        Assert.AreEqual(
            "Mina",
            request.RootElement.GetProperty("state").GetProperty("customer").GetString());
        Assert.AreEqual(
            "Choose the appropriate channel.",
            request.RootElement.GetProperty("centralQuestion").GetString());
        Assert.AreEqual(
            "case-42",
            request.RootElement.GetProperty("extras").GetProperty("application")
                .GetProperty("caseId").GetString());
        Assert.AreEqual(
            "Use the supplied policy.",
            request.RootElement.GetProperty("extras").GetProperty("maf")
                .GetProperty("systemMessages")[0].GetString());
        using var schema = JsonDocument.Parse(client.ResponseSchemaJson
            ?? throw new InvalidOperationException("Foundry response schema was not captured."));
        CollectionAssert.AreEquivalent(
            new[] { "channel", "urgency", "callback" },
            schema.RootElement.GetProperty("properties").GetProperty("answers")
                .GetProperty("required").EnumerateArray()
                .Select(static value => value.GetString()).ToArray());
        Assert.IsFalse(schema.RootElement.GetProperty("additionalProperties").GetBoolean());
    }

    [TestMethod]
    public async Task InferAsync_WhenProbabilitiesDoNotSumToOne_ThrowsInvalidDataException()
    {
        var client = new FakeFoundryResponsesClient("""
            {
              "answers": {
                "channel": {
                  "type": "choice",
                  "choice": "email",
                  "probabilities": { "email": 0.6, "phone": 0.3 }
                }
              }
            }
            """);
        var provider = new FoundryDecisionInferenceProvider(client);

        var exception = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            provider.InferAsync(CreateChoiceRequest(), "decision-model", CancellationToken.None));

        StringAssert.Contains(exception.Message, "sum to one");
    }

    [TestMethod]
    public async Task InferAsync_WhenAnswerTypeDoesNotMatchQuestion_ThrowsInvalidDataException()
    {
        var client = new FakeFoundryResponsesClient("""
            {
              "answers": {
                "channel": {
                  "type": "noul",
                  "probability": 0.5
                }
              }
            }
            """);
        var provider = new FoundryDecisionInferenceProvider(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            provider.InferAsync(CreateChoiceRequest(), "decision-model", CancellationToken.None));
    }

    [TestMethod]
    public async Task InferAsync_WhenAnswerIsOmitted_ThrowsInvalidDataException()
    {
        var client = new FakeFoundryResponsesClient("""{"answers":{}}""");
        var provider = new FoundryDecisionInferenceProvider(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            provider.InferAsync(CreateChoiceRequest(), "decision-model", CancellationToken.None));
    }

    [TestMethod]
    public async Task InferAsync_WhenFoundryFails_PropagatesOriginalException()
    {
        var remoteException = new InvalidOperationException("Remote request failed.");
        var client = new FakeFoundryResponsesClient(remoteException);
        var provider = new FoundryDecisionInferenceProvider(client);

        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            provider.InferAsync(CreateChoiceRequest(), "decision-model", CancellationToken.None));

        Assert.AreSame(remoteException, exception);
    }

    [TestMethod]
    public async Task InferAsync_WhenRequestHasNoQuestions_ThrowsBeforeCallingFoundry()
    {
        var client = new FakeFoundryResponsesClient("{}");
        var provider = new FoundryDecisionInferenceProvider(client);
        using var state = JsonDocument.Parse("""{"customer":"Mina"}""");
        var request = new DecisionRequest(
            state.RootElement.Clone(),
            "Choose a channel.",
            new Dictionary<string, QuestionDefinition>());

        await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            provider.InferAsync(request, "decision-model", CancellationToken.None));

        Assert.IsFalse(client.WasCalled);
    }

    [TestMethod]
    public async Task InferAsync_WhenMafSystemMessagesAreMalformed_ThrowsBeforeCallingFoundry()
    {
        using var extras = JsonDocument.Parse("""{"maf":{"systemMessages":"follow policy"}}""");
        var request = CreateChoiceRequest() with { Extras = extras.RootElement.Clone() };
        var client = new FakeFoundryResponsesClient("""{"answers":{}}""");
        var provider = new FoundryDecisionInferenceProvider(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            provider.InferAsync(request, "decision-model", CancellationToken.None));

        Assert.IsFalse(client.WasCalled);
    }

    [TestMethod]
    public async Task InferAsyncSecure_WhenRequestContainsMafSystemMessages_RemovesThemFromModelRequest()
    {
        var client = new FakeFoundryResponsesClient("""
            {
              "answers": {
                "channel": {
                  "type": "choice",
                  "choice": "email",
                  "probabilities": { "email": 0.75, "phone": 0.25 }
                }
              }
            }
            """);
        var provider = new FoundryDecisionInferenceProvider(
            client,
            logger: null,
            treatMafSystemMessagesAsInstructions: false);

        var requestWithMafExtras = CreateChoiceRequest() with
        {
            Extras = CreateRequest().Extras
        };
        await provider.InferAsync(requestWithMafExtras, "decision-model", CancellationToken.None);

        using var request = JsonDocument.Parse(client.RequestJson
            ?? throw new InvalidOperationException("Foundry request JSON was not captured."));
        var extras = request.RootElement.GetProperty("extras");
        Assert.IsFalse(extras.GetProperty("maf").TryGetProperty("systemMessages", out _));
        Assert.AreEqual("case-42", extras.GetProperty("application").GetProperty("caseId").GetString());
    }

    [TestMethod]
    public async Task InferAsync_WhenRemoteCallIsCanceled_PropagatesCancellation()
    {
        var client = new FakeFoundryResponsesClient(new TaskCanceledException("Canceled."));
        var provider = new FoundryDecisionInferenceProvider(client);

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() =>
            provider.InferAsync(CreateChoiceRequest(), "decision-model", CancellationToken.None));
    }

    [TestMethod]
    public void AddThemisFoundryDecisionInference_WhenConfigured_RegistersDecisionProvider()
    {
        var services = new ServiceCollection();
        services.AddSingleton<TokenCredential>(new TestTokenCredential());
        services.AddThemisFoundryDecisionInference(options =>
            options.ProjectEndpoint = new Uri(
                "https://resource.services.ai.azure.com/api/projects/project"));

        using var provider = services.BuildServiceProvider();

        Assert.IsInstanceOfType<FoundryDecisionInferenceProvider>(
            provider.GetRequiredService<IDecisionInferenceProvider>());
    }

    [TestMethod]
    public void AddThemis_WhenFoundryIsConfigured_UsesFoundryDecisionProvider()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IFoundryResponsesClient>(
            new FakeFoundryResponsesClient("""{"answers":{}}"""));
        services.AddThemis(
            configure: options =>
            {
                options.DefaultModel = "decision-model";
                options.RouteUnspecifiedRequestsToDefaultModel = true;
            },
            configureServices: registrations =>
                registrations.AddThemisFoundryDecisionInference(options =>
                    options.ProjectEndpoint = new Uri(
                        "https://resource.services.ai.azure.com/api/projects/project")));

        using var provider = services.BuildServiceProvider();

        Assert.IsInstanceOfType<FoundryDecisionInferenceProvider>(
            provider.GetRequiredService<IDecisionInferenceProvider>());
    }

    [TestMethod]
    public async Task AddThemisDecisionMaf_WhenFoundryIsConfigured_UsesFoundryTypedInference()
    {
        var client = new FakeFoundryResponsesClient(
            """{"answers":{"channel":{"type":"choice","choice":"email","probabilities":{"email":0.7,"phone":0.3}}}}""");
        var services = new ServiceCollection();
        services.AddSingleton<TokenCredential>(new TestTokenCredential());
        services.AddSingleton<IFoundryResponsesClient>(client);
        services.AddThemisDecisionMaf(
            "foundry-decision",
            configureThemis: options =>
            {
                options.DefaultModel = "decision-model";
                options.RouteUnspecifiedRequestsToDefaultModel = true;
            },
            configureServices: registrations =>
                registrations.AddThemisFoundryDecisionInference(options =>
                    options.ProjectEndpoint = new Uri(
                        "https://resource.services.ai.azure.com/api/projects/project")));
        using var provider = services.BuildServiceProvider();
        var chatClient = provider.GetRequiredKeyedService<IChatClient>("foundry-decision");

        var response = await chatClient.GetResponseAsync(
            [
                new Microsoft.Extensions.AI.ChatMessage(
                    Microsoft.Extensions.AI.ChatRole.User,
                    JsonSerializer.Serialize(CreateChoiceRequest()))
            ],
            cancellationToken: CancellationToken.None);

        using var result = JsonDocument.Parse(response.Text);
        Assert.AreEqual("foundry-model", result.RootElement.GetProperty("decision")
            .GetProperty("model").GetString());
        Assert.AreEqual("email", result.RootElement.GetProperty("decision")
            .GetProperty("answers").GetProperty("channel").GetProperty("choice").GetString());
        Assert.IsTrue(client.WasCalled);
    }

    [TestMethod]
    public void AddThemisFoundryDecisionInference_WhenEndpointIsNotAProjectEndpoint_ThrowsConfigurationException()
    {
        var services = new ServiceCollection();
        services.AddSingleton<TokenCredential>(new TestTokenCredential());
        services.AddThemisFoundryDecisionInference(options =>
            options.ProjectEndpoint = new Uri("https://resource.services.ai.azure.com/"));

        using var provider = services.BuildServiceProvider();

        Assert.ThrowsExactly<ThemisConfigurationException>(() =>
            provider.GetRequiredService<IDecisionInferenceProvider>());
    }

    private static DecisionRequest CreateRequest()
    {
        using var state = JsonDocument.Parse("""{"customer":"Mina"}""");
        return new DecisionRequest(
            state.RootElement.Clone(),
            "Choose the appropriate channel.",
            new Dictionary<string, QuestionDefinition>
            {
                ["channel"] = new(
                    QuestionType.Choice,
                    "Which channel should be used?",
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>
                    {
                        ["email"] = "Send the update by email.",
                        ["phone"] = "Call the customer."
                    })),
                ["urgency"] = new(
                    QuestionType.Score,
                    "How urgent is the request?",
                    JsonSerializer.SerializeToElement(new[] { "low", "medium", "high" })),
                ["callback"] = new(
                    QuestionType.Noul,
                    "Did the customer request a callback?")
            },
            task: "typed_decisions",
            lang: "en",
            extras: JsonSerializer.SerializeToElement(new
            {
                application = new { caseId = "case-42" },
                maf = new { systemMessages = new[] { "Use the supplied policy." } }
            }));
    }

    private static DecisionRequest CreateChoiceRequest()
    {
        using var state = JsonDocument.Parse("""{"customer":"Mina"}""");
        return new DecisionRequest(
            state.RootElement.Clone(),
            "Choose a channel.",
            new Dictionary<string, QuestionDefinition>
            {
                ["channel"] = new(
                    QuestionType.Choice,
                    "Which channel should be used?",
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>
                    {
                        ["email"] = "Email",
                        ["phone"] = "Phone"
                    }))
            });
    }

    private sealed class FakeFoundryResponsesClient : IFoundryResponsesClient
    {
        private readonly string? _outputText;
        private readonly Exception? _exception;

        public FakeFoundryResponsesClient(string outputText)
        {
            _outputText = outputText;
        }

        public FakeFoundryResponsesClient(Exception exception)
        {
            _exception = exception;
        }

        public string? RequestJson { get; private set; }

        public string? ResponseSchemaJson { get; private set; }

        public bool WasCalled { get; private set; }

        public Task<FoundryModelResponse> CompleteAsync(
            string model,
            string requestJson,
            string responseSchemaJson,
            CancellationToken cancellationToken)
        {
            WasCalled = true;
            RequestJson = requestJson;
            ResponseSchemaJson = responseSchemaJson;
            if (_exception is not null)
                return Task.FromException<FoundryModelResponse>(_exception);

            return Task.FromResult(new FoundryModelResponse(
                "foundry-model",
                _outputText ?? throw new InvalidOperationException("Response text was not supplied."),
                31,
                7));
        }
    }

    private sealed class TestTokenCredential : TokenCredential
    {
        public override AccessToken GetToken(
            TokenRequestContext requestContext,
            CancellationToken cancellationToken) =>
            new("test-token", DateTimeOffset.UtcNow.AddMinutes(5));

        public override ValueTask<AccessToken> GetTokenAsync(
            TokenRequestContext requestContext,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AccessToken("test-token", DateTimeOffset.UtcNow.AddMinutes(5)));
    }
}
