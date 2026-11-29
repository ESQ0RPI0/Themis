using System.Net;
using System.Text;
using System.Text.Json;
using OllamaSharp.Models.Exceptions;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Providers;

namespace Themis.Tests;

[TestClass]
public sealed class OllamaSystemOneDecisionInferenceProviderTests
{
    [TestMethod]
    public async Task InferAsync_WhenRequestContainsAllQuestionTypes_SendsSystemOneRequestAndMapsAnswers()
    {
        string? requestBody = null;
        string? requestPath = null;
        using var httpClient = CreateClient(new FixtureHandler(async (request, cancellationToken) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            requestPath = request.RequestUri?.AbsolutePath;
            return JsonResponse("""
                {
                  "model": "nimble",
                  "answers": {
                    "choice": {
                      "type": "choice",
                      "choice": "phone",
                      "probabilities": { "email": 0.25, "phone": 0.75 },
                      "confidence": 0.278
                    },
                    "score": {
                      "type": "score",
                      "score": 1.3,
                      "legend": { "0": "low", "1": "medium", "2": "high" },
                      "probabilities": { "0": 0.2, "1": 0.3, "2": 0.5 },
                      "confidence": 0.08
                    },
                    "noul": {
                      "type": "noul",
                      "noul": 0.8
                    }
                  },
                  "usage": { "input_tokens": 21, "output_tokens": 3 }
                }
                """);
        }));
        var provider = new OllamaSystemOneDecisionInferenceProvider(new FixtureHttpClientFactory(httpClient));
        using var requestExtras = JsonDocument.Parse(
            """{"application":{"caseId":"case-42"},"themis":{"currentResults":[{"type":"choice","choice":"email"}]}}""");

        var response = await provider.InferAsync(
            CreateRequest(extras: requestExtras.RootElement.Clone()),
            "nimble",
            CancellationToken.None);

        Assert.AreEqual("/v1/systemone", requestPath);
        Assert.AreEqual("nimble", response.Model);
        Assert.HasCount(3, response.Answers);
        Assert.AreEqual(21, response.Usage.InputTokens);
        Assert.AreEqual<int?>(3, response.Usage.OutputTokens);
        Assert.AreEqual(3, response.Usage.Questions);
        Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["choice"]);
        Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["score"]);
        Assert.IsInstanceOfType<NoulAnswer>(response.Answers["noul"]);
        var choice = (ChoiceAnswer)response.Answers["choice"];
        Assert.AreEqual("phone", choice.Choice);
        Assert.AreEqual(0.75, choice.Confidence);
        var score = (ScoreAnswer)response.Answers["score"];
        Assert.AreEqual(2d, score.Score);
        Assert.AreEqual(1.3, score.ExpectedScore, 0.0001);
        Assert.AreEqual(0.5, score.Confidence);
        var noul = (NoulAnswer)response.Answers["noul"];
        Assert.AreEqual(0.8, noul.Noul);
        Assert.AreEqual(0.8, noul.Confidence);

        using var json = JsonDocument.Parse(requestBody
            ?? throw new InvalidOperationException("The System One request body was not captured."));
        var root = json.RootElement;
        Assert.AreEqual("nimble", root.GetProperty("model").GetString());
        var state = root.GetProperty("state");
        Assert.AreEqual("Mina", state.GetProperty("state").GetProperty("customer").GetString());
        Assert.IsFalse(state.TryGetProperty("task", out _));
        Assert.IsFalse(state.TryGetProperty("lang", out _));
        var extras = state.GetProperty("extras");
        Assert.AreEqual(1, extras.GetProperty("themis").GetProperty("schemaVersion").GetInt32());
        Assert.AreEqual(
            "Choose an appropriate channel.",
            extras.GetProperty("themis").GetProperty("centralQuestion").GetString());
        Assert.AreEqual(
            "email",
            extras.GetProperty("themis").GetProperty("currentResults")[0].GetProperty("choice").GetString());
        Assert.AreEqual(
            "case-42",
            extras.GetProperty("application").GetProperty("caseId").GetString());
        Assert.AreEqual("choice", root.GetProperty("questions").GetProperty("choice").GetProperty("type").GetString());
        CollectionAssert.AreEqual(
            new[] { "low", "medium", "high" },
            root.GetProperty("questions").GetProperty("score").GetProperty("criteria")
                .EnumerateArray().Select(static criterion => criterion.GetString()).ToArray());
    }

    [TestMethod]
    public async Task InferAsync_WhenScoreCriteriaIsAnObject_PreservesLabelsAndDescriptions()
    {
        string? requestBody = null;
        using var httpClient = CreateClient(new FixtureHandler(async (request, cancellationToken) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse("""
                {
                  "model": "nimble",
                  "answers": {
                    "score": {
                      "type": "score",
                      "score": 0.75,
                      "legend": { "0": "Routine", "1": "Critical" },
                      "probabilities": { "0": 0.25, "1": 0.75 },
                      "confidence": 0.19
                    }
                  },
                  "usage": { "input_tokens": 10, "output_tokens": 1 }
                }
                """);
        }));
        var provider = new OllamaSystemOneDecisionInferenceProvider(new FixtureHttpClientFactory(httpClient));
        using var criteria = JsonDocument.Parse("""{"routine":"Routine","critical":"Critical"}""");
        var request = CreateRequest(
            new Dictionary<string, QuestionDefinition>
            {
                ["score"] = new(
                    QuestionType.Score,
                    "How urgent is this?",
                    criteria.RootElement.Clone())
            });

        var response = await provider.InferAsync(request, "nimble", CancellationToken.None);

        var score = (ScoreAnswer)response.Answers["score"];
        CollectionAssert.AreEqual(new[] { "routine", "critical" }, score.Legend.ToArray());
        Assert.AreEqual(1d, score.Score);
        Assert.AreEqual(0.75, score.Probabilities["critical"]);
        using var json = JsonDocument.Parse(requestBody
            ?? throw new InvalidOperationException("The System One request body was not captured."));
        CollectionAssert.AreEqual(
            new[] { "Routine", "Critical" },
            json.RootElement.GetProperty("questions").GetProperty("score").GetProperty("criteria")
                .EnumerateArray().Select(static criterion => criterion.GetString()).ToArray());
    }

    [TestMethod]
    public async Task InferAsync_WhenChoiceCriteriaAreInvalid_ThrowsBeforeSendingRequest()
    {
        using var httpClient = CreateClient(new FixtureHandler((_, _) =>
            throw new InvalidOperationException("The HTTP handler should not be called.")));
        var provider = new OllamaSystemOneDecisionInferenceProvider(new FixtureHttpClientFactory(httpClient));
        using var criteria = JsonDocument.Parse("""{"only":"one"}""");
        var request = CreateRequest(
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Select one.",
                    criteria.RootElement.Clone())
            });

        var exception = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            provider.InferAsync(request, "nimble", CancellationToken.None));

        StringAssert.Contains(exception.Message, "between 2 and");
    }

    [TestMethod]
    public async Task InferAsync_WhenWithExpressionIntroducesBlankCentralQuestion_ThrowsBeforeSendingRequest()
    {
        using var httpClient = CreateClient(new FixtureHandler((_, _) =>
            throw new InvalidOperationException("The HTTP handler should not be called.")));
        var provider = new OllamaSystemOneDecisionInferenceProvider(new FixtureHttpClientFactory(httpClient));
        var request = CreateRequest() with { CentralQuestion = string.Empty };

        var exception = await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
            provider.InferAsync(request, "nimble", CancellationToken.None));

        StringAssert.Contains(exception.Message, "CentralQuestion");
    }

    [TestMethod]
    public async Task InferAsync_WhenScoreCriteriaExceedSystemOneLimit_ThrowsBeforeSendingRequest()
    {
        const int TooManyCriteria = 11;
        using var httpClient = CreateClient(new FixtureHandler((_, _) =>
            throw new InvalidOperationException("The HTTP handler should not be called.")));
        var provider = new OllamaSystemOneDecisionInferenceProvider(new FixtureHttpClientFactory(httpClient));
        var criteria = JsonSerializer.SerializeToElement(
            Enumerable.Range(0, TooManyCriteria).Select(static index => $"level-{index}").ToArray());
        var request = CreateRequest(
            new Dictionary<string, QuestionDefinition>
            {
                ["score"] = new(QuestionType.Score, "How high is the score?", criteria)
            });

        var exception = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            provider.InferAsync(request, "nimble", CancellationToken.None));

        StringAssert.Contains(exception.Message, "between 2 and 10");
    }

    [TestMethod]
    public async Task InferAsync_WhenChoiceDistributionDoesNotSumToOne_ThrowsInvalidDataException()
    {
        using var httpClient = CreateClient(new FixtureHandler((_, _) =>
            Task.FromResult(JsonResponse("""
                {
                  "model": "nimble",
                  "answers": {
                    "choice": {
                      "type": "choice",
                      "choice": "email",
                      "probabilities": { "email": 0.6, "phone": 0.6 }
                    }
                  },
                  "usage": { "input_tokens": 10, "output_tokens": 1 }
                }
                """))));
        var provider = new OllamaSystemOneDecisionInferenceProvider(new FixtureHttpClientFactory(httpClient));
        var request = CreateRequest(
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Which contact channel should we use?",
                    JsonSerializer.SerializeToElement(new { email = "Email", phone = "Phone" }))
            });

        var exception = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            provider.InferAsync(request, "nimble", CancellationToken.None));

        StringAssert.Contains(exception.Message, "sum to one");
    }

    [TestMethod]
    public async Task InferAsync_WhenScoreDoesNotMatchProbabilities_ThrowsInvalidDataException()
    {
        using var httpClient = CreateClient(new FixtureHandler((_, _) =>
            Task.FromResult(JsonResponse("""
                {
                  "model": "nimble",
                  "answers": {
                    "score": {
                      "type": "score",
                      "score": 2,
                      "legend": { "0": "low", "1": "high" },
                      "probabilities": { "0": 0.5, "1": 0.5 }
                    }
                  },
                  "usage": { "input_tokens": 10, "output_tokens": 1 }
                }
                """))));
        var provider = new OllamaSystemOneDecisionInferenceProvider(new FixtureHttpClientFactory(httpClient));
        var request = CreateRequest(
            new Dictionary<string, QuestionDefinition>
            {
                ["score"] = new(
                    QuestionType.Score,
                    "How urgent is this?",
                    JsonSerializer.SerializeToElement(new[] { "low", "high" }))
            });

        var exception = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            provider.InferAsync(request, "nimble", CancellationToken.None));

        StringAssert.Contains(exception.Message, "invalid expected score");
    }

    [TestMethod]
    public async Task InferAsync_WhenOllamaReturnsAnError_PropagatesOllamaException()
    {
        using var httpClient = CreateClient(new FixtureHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("""{"error":"model is not System One compatible"}""")
            })));
        var provider = new OllamaSystemOneDecisionInferenceProvider(new FixtureHttpClientFactory(httpClient));

        await Assert.ThrowsExactlyAsync<OllamaException>(() =>
            provider.InferAsync(CreateRequest(), "not-system-one", CancellationToken.None));
    }

    [TestMethod]
    public async Task InferAsync_WhenCancellationIsRequested_PropagatesCancellation()
    {
        using var httpClient = CreateClient(new FixtureHandler((_, cancellationToken) =>
            Task.FromCanceled<HttpResponseMessage>(cancellationToken)));
        var provider = new OllamaSystemOneDecisionInferenceProvider(new FixtureHttpClientFactory(httpClient));
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() =>
            provider.InferAsync(CreateRequest(), "nimble", cancellationTokenSource.Token));
    }

    private static DecisionRequest CreateRequest(
        IReadOnlyDictionary<string, QuestionDefinition>? questions = null,
        JsonElement? extras = null)
    {
        using var state = JsonDocument.Parse("""{"customer":"Mina"}""");
        return new DecisionRequest(
            state.RootElement.Clone(),
            "Choose an appropriate channel.",
            questions ??
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Which contact channel should we use?",
                    JsonSerializer.SerializeToElement(new { email = "Email", phone = "Phone" })),
                ["score"] = new(
                    QuestionType.Score,
                    "How urgent is this?",
                    JsonSerializer.SerializeToElement(new[] { "low", "medium", "high" })),
                ["noul"] = new(
                    QuestionType.Noul,
                    "Has the customer requested a callback?",
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>
                    {
                        ["false"] = "No callback requested",
                        ["true"] = "A callback was requested"
                    }))
            },
            task: "typed_decisions",
            lang: "en",
            extras: extras);
    }

    private static HttpClient CreateClient(HttpMessageHandler handler) =>
        new(handler) { BaseAddress = new Uri("http://localhost:11434/") };

    private static HttpResponseMessage JsonResponse(string content) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(content, Encoding.UTF8, "application/json")
        };

    private sealed class FixtureHttpClientFactory(HttpClient httpClient) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => httpClient;
    }

    private sealed class FixtureHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responseFactory)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            responseFactory(request, cancellationToken);
    }
}
