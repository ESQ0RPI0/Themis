using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Themis.Common;
using Themis.Common.Exceptions;
using Themis.Core.Interfaces;
using Themis.Inference.Remote.Jev;
using ThemisChoiceAnswer = Themis.Common.Answers.ChoiceAnswer;
using ThemisScoreAnswer = Themis.Common.Answers.ScoreAnswer;

namespace Themis.Tests;

[TestClass]
public sealed class JevDecisionInferenceProviderTests
{
    [TestMethod]
    public async Task InferAsync_WhenApiKeyEnvironmentVariableIsConfigured_SendsBearerAuthorization()
    {
        var environmentVariableName = $"THEMIS_TEST_JEV_API_KEY_{Guid.NewGuid():N}";
        var previousValue = Environment.GetEnvironmentVariable(environmentVariableName);
        const string apiKey = " test-key ";
        string? authorization = null;

        try
        {
            Environment.SetEnvironmentVariable(environmentVariableName, apiKey);

            var services = new ServiceCollection();
            services.AddThemisJevDecisionInference(
                (_, client) => client.BaseAddress = new Uri("https://api.typesafe.ai/"),
                environmentVariableName)
                .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler((request, _) =>
                {
                    authorization = request.Headers.Authorization?.ToString();
                    return Task.FromResult(JsonResponse("""
                        {
                          "model": "jev-1",
                          "answers": {
                            "choice": {
                              "type": "choice",
                              "choice": "keep",
                              "probabilities": { "keep": 0.8, "close": 0.2 },
                              "confidence": 0.8
                            }
                          },
                          "usage": { "input_tokens": 1, "output_tokens": 1 }
                        }
                        """));
                }));
            using var serviceProvider = services.BuildServiceProvider();
            var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();

            await provider.InferAsync(CreateChoiceRequest(), "jev-1", CancellationToken.None);

            Assert.AreEqual("Bearer test-key", authorization);
        }
        finally
        {
            Environment.SetEnvironmentVariable(environmentVariableName, previousValue);
        }
    }

    [TestMethod]
    public void AddThemisJevDefaultDecisionInference_WhenApiKeyEnvironmentVariableIsMissing_ThrowsThemisConfigurationException()
    {
        var environmentVariableName = $"THEMIS_TEST_JEV_MISSING_API_KEY_{Guid.NewGuid():N}";
        var previousValue = Environment.GetEnvironmentVariable(environmentVariableName);

        try
        {
            Environment.SetEnvironmentVariable(environmentVariableName, null);
            var services = new ServiceCollection();

            Assert.ThrowsExactly<ThemisConfigurationException>(
                () => services.AddThemisJevDecisionInference((_, _) => { }, environmentVariableName));
        }
        finally
        {
            Environment.SetEnvironmentVariable(environmentVariableName, previousValue);
        }
    }

    [TestMethod]
    public void AddThemisJevDefaultDecisionInference_WhenApiKeyContainsWhitespace_ThrowsThemisConfigurationException()
    {
        var environmentVariableName = $"THEMIS_TEST_JEV_INVALID_API_KEY_{Guid.NewGuid():N}";
        var previousValue = Environment.GetEnvironmentVariable(environmentVariableName);

        try
        {
            Environment.SetEnvironmentVariable(environmentVariableName, "invalid key");
            var services = new ServiceCollection();

            Assert.ThrowsExactly<ThemisConfigurationException>(
                () => services.AddThemisJevDefaultDecisionInference(environmentVariableName));
        }
        finally
        {
            Environment.SetEnvironmentVariable(environmentVariableName, previousValue);
        }
    }

    [TestMethod]
    public async Task InferAsync_WhenJevReturnsAllAnswerTypes_MapsThemToThemisContract()
    {
        string? requestBody = null;
        string? requestUri = null;
        string? authorization = null;
        var services = new ServiceCollection();
        services.AddThemisJevDecisionInference((_, client) =>
            {
                client.BaseAddress = new Uri("https://api.typesafe.ai/");
                client.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", "test-key");
            }, apiKeyEnvironmentVariableName: null)
            .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler(async (request, cancellationToken) =>
            {
                requestUri = request.RequestUri?.ToString();
                authorization = request.Headers.Authorization?.ToString();
                var content = request.Content
                    ?? throw new InvalidOperationException("The Jev request body was not created.");
                requestBody = await content.ReadAsStringAsync(cancellationToken);
                return JsonResponse("""
                {
                  "model": "jev-1",
                  "answers": {
                    "choice": {
                      "type": "choice",
                      "choice": "keep",
                      "probabilities": { "keep": 0.8, "close": 0.2 },
                      "confidence": 0.1
                    },
                    "score": {
                      "type": "score",
                      "score": 0.75,
                      "legend": { "0": "low", "1": "high" },
                      "probabilities": { "0": 0.25, "1": 0.75 },
                      "confidence": 0.2
                    },
                    "noul": { "type": "noul", "noul": 0.9 }
                  },
                  "usage": { "input_tokens": 22, "output_tokens": 4 }
                }
                """);
            }));
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();
        var request = CreateRequest();

        var response = await provider.InferAsync(request, "jev-1", CancellationToken.None);

        Assert.AreEqual("jev-1", response.Model);
        Assert.AreEqual(22, response.Usage.InputTokens);
        Assert.AreEqual<int?>(4, response.Usage.OutputTokens);
        Assert.AreEqual(3, response.Answers.Count);
        Assert.AreEqual("https://api.typesafe.ai/v1/systemone", requestUri);
        Assert.AreEqual("Bearer test-key", authorization);
        var choice = (ThemisChoiceAnswer)response.Answers["choice"];
        Assert.AreEqual("keep", choice.Choice);
        Assert.AreEqual(0.8, choice.Confidence, 0.0001);
        var score = (ThemisScoreAnswer)response.Answers["score"];
        Assert.AreEqual(1d, score.Score);
        Assert.AreEqual(0.75, score.ExpectedScore, 0.0001);
        Assert.AreEqual(0.75, score.Confidence, 0.0001);
        var noul = (Themis.Common.NoulAnswer)response.Answers["noul"];
        Assert.AreEqual(0.9, noul.Probability, 0.0001);

        using var json = JsonDocument.Parse(
            requestBody ?? throw new InvalidOperationException("The Jev request body was not captured."));
        Assert.AreEqual("jev-1", json.RootElement.GetProperty("model").GetString());
        Assert.AreEqual(
            "Choose an appropriate response.",
            json.RootElement.GetProperty("state").GetProperty("extras")
                .GetProperty("themis").GetProperty("centralQuestion").GetString());
        Assert.AreEqual(
            "A-17",
            json.RootElement.GetProperty("state").GetProperty("state")
                .GetProperty("account").GetString());
        Assert.AreEqual(
            "low",
            json.RootElement.GetProperty("questions").GetProperty("score")
                .GetProperty("criteria")[0].GetString());
    }

    [TestMethod]
    public async Task InferAsync_WhenProbabilityDistributionIsInvalid_ThrowsInvalidDataException()
    {
        var services = new ServiceCollection();
        services.AddThemisJevDefaultDecisionInference(apiKeyEnvironmentVariableName: null)
            .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler((_, _) =>
            Task.FromResult(JsonResponse("""
                {
                  "model": "jev-1",
                  "answers": {
                    "choice": {
                      "type": "choice",
                      "choice": "keep",
                      "probabilities": { "keep": 0.2, "close": 0.2 },
                      "confidence": 0.1
                    }
                  },
                  "usage": { "input_tokens": 5, "output_tokens": 1 }
                }
                """))));
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();

        await Assert.ThrowsExactlyAsync<InvalidDataException>(
            () => provider.InferAsync(
                CreateChoiceRequest(),
                "jev-1",
                CancellationToken.None));
    }

    [TestMethod]
    public async Task InferAsync_WhenSuccessfulResponseContainsInvalidJson_ThrowsInvalidDataException()
    {
        var services = new ServiceCollection();
        services.AddThemisJevDefaultDecisionInference(apiKeyEnvironmentVariableName: null)
            .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler((_, _) =>
                Task.FromResult(JsonResponse("{"))));
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();

        await Assert.ThrowsExactlyAsync<InvalidDataException>(
            () => provider.InferAsync(
                CreateChoiceRequest(),
                "jev-1",
                CancellationToken.None));
    }

    [TestMethod]
    public async Task InferAsync_WhenCallerCancelsHttpRequest_PropagatesCancellation()
    {
        var requestStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var services = new ServiceCollection();
        services.AddThemisJevDefaultDecisionInference(apiKeyEnvironmentVariableName: null)
            .ConfigurePrimaryHttpMessageHandler(() => new FixtureHandler(async (_, cancellationToken) =>
        {
            requestStarted.TrySetResult(true);
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return JsonResponse("{}");
        }));
        using var serviceProvider = services.BuildServiceProvider();
        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();
        using var cancellationSource = new CancellationTokenSource();

        var inference = provider.InferAsync(CreateChoiceRequest(), "jev-1", cancellationSource.Token);
        await requestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        cancellationSource.Cancel();

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => inference);
    }

    private static DecisionRequest CreateRequest() =>
        new(
            JsonSerializer.SerializeToElement(new { account = "A-17" }),
            "Choose an appropriate response.",
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Should this account remain active?",
                    ParseJson("""{"keep":"Keep active","close":"Close account"}""")),
                ["score"] = new(
                    QuestionType.Score,
                    "How urgent is this?",
                    ParseJson("""{"routine":"low","critical":"high"}""")),
                ["noul"] = new(QuestionType.Noul, "Is this account verified?")
            },
            extras: ParseJson("""{"application":{"caseId":"case-7"}}"""));

    private static DecisionRequest CreateChoiceRequest() =>
        new(
            JsonSerializer.SerializeToElement(new { account = "A-17" }),
            "Choose an appropriate response.",
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Should this account remain active?",
                    ParseJson("""{"keep":"Keep active","close":"Close account"}"""))
            });

    private static JsonElement ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class FixtureHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
