using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;
using Themis.Tests.Models;

namespace Themis.Tests;

[TestClass]
public sealed class ThemisDecisionRouterTests
{
    [TestMethod]
    public async Task PredictAsync_WithTypedQuestions_ReturnsAllAnswerVariants()
    {
        // Arrange
        var provider = new TestDecisionInferenceProvider();
        var router = new ThemisDecisionRouter(provider);
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { customer = "Mina", issue = "duplicate March invoice" }),
            "How should the support team resolve Mina's duplicate March invoice?",
            new Dictionary<string, QuestionDefinition>
            {
                ["department"] = new(
                    QuestionType.Choice,
                    "Which team should own the follow-up?",
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>
                    {
                        ["billing"] = "payment corrections and refunds",
                        ["account_support"] = "account access and profile changes",
                        ["technical_support"] = "product defects and outages",
                        ["customer_care"] = "follow-up and retention"
                    })),
                ["urgency"] = new(
                    QuestionType.Score,
                    "How urgently should the team respond?",
                    JsonSerializer.SerializeToElement(new[] { "routine", "soon", "urgent", "critical" })),
                ["churn"] = new(QuestionType.Noul, "Is the customer likely to cancel after this billing issue?")
            });

        // Act
        var result = await router.PredictAsync(request, CancellationToken.None);

        // Assert
        Assert.HasCount(3, result.Answers);
        Assert.AreEqual("english", result.Model);
    }

    [TestMethod]
    public async Task PredictRoutedAsync_WhenProviderIsRegisteredBothKeyedAndUnkeyed_UsesSelectedRegistration()
    {
        // Arrange
        var unkeyedProvider = new BatchTestDecisionInferenceProvider(
            (_, model, _) => Task.FromResult(CreateProviderResponse(model, 1)));
        var keyedProvider = new BatchTestDecisionInferenceProvider(
            (_, model, _) => Task.FromResult(CreateProviderResponse(model, 2)));
        var services = new ServiceCollection();
        services.AddSingleton<IDecisionInferenceProvider>(unkeyedProvider);
        services.AddThemisKeyedDecisionInferenceProvider("secondary", _ => keyedProvider);
        services.AddThemisDecisionRouter(new DecisionRouterOptions("batch-model", MaxLoaded: 2)
        {
            RouteUnspecifiedRequestsToDefaultModel = true
        });
        using var serviceProvider = services.BuildServiceProvider();
        var router = serviceProvider.GetRequiredService<ThemisDecisionRouter>();
        var decisionRequest = CreateRequest(7);

        // Act
        var defaultResponse = await router.PredictAsync(decisionRequest, CancellationToken.None);
        var keyedResponse = await router.PredictRoutedAsync(
            new RouteRequest(decisionRequest, "secondary"),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(1, defaultResponse.Usage.InputTokens);
        Assert.AreEqual(2, keyedResponse.Usage.InputTokens);
        Assert.IsNull(defaultResponse.Routing?.ProviderKey);
        Assert.AreEqual("secondary", keyedResponse.Routing?.ProviderKey);
        CollectionAssert.AreEqual(new[] { "batch-model", "batch-model" }, router.Loaded.ToArray());
    }

    [TestMethod]
    public async Task PredictRoutedAsync_WhenOnlyKeyedProviderIsRegistered_UsesRoutedProvider()
    {
        // Arrange
        var keyedProvider = new BatchTestDecisionInferenceProvider(
            (_, model, _) => Task.FromResult(CreateProviderResponse(model, 3)));
        var services = new ServiceCollection();
        services.AddThemisKeyedDecisionInferenceProvider("secondary", _ => keyedProvider);
        services.AddThemisDecisionRouter(new DecisionRouterOptions("batch-model")
        {
            RouteUnspecifiedRequestsToDefaultModel = true
        });
        using var serviceProvider = services.BuildServiceProvider();
        var router = serviceProvider.GetRequiredService<ThemisDecisionRouter>();

        // Act
        var response = await router.PredictRoutedAsync(
            new RouteRequest(CreateRequest(5), "secondary"),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(3, response.Usage.InputTokens);
        Assert.AreEqual("secondary", response.Routing?.ProviderKey);
    }

    [TestMethod]
    public async Task PredictAsync_WhenSingleModelIdIsRouterAlias_PreservesManifestModelId()
    {
        // Arrange
        var router = new ThemisDecisionRouter(
            new TestDecisionInferenceProvider(),
            new DecisionRouterOptions("en")
            {
                RouteUnspecifiedRequestsToDefaultModel = true
            });
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { customer = "Mina", request = "billing update" }),
            "How should the customer receive the billing update?",
            new Dictionary<string, QuestionDefinition>
            {
                ["decision"] = new(
                    QuestionType.Choice,
                    "Choose a contact method.",
                    JsonSerializer.SerializeToElement(
                        new[] { "email", "phone call", "text message", "scheduled appointment" }))
            });

        // Act
        var response = await router.PredictAsync(request, CancellationToken.None);

        // Assert
        Assert.AreEqual("en", response.Model);
    }

    [TestMethod]
    public void Preload_WhenSingleModelProviderUsesDefaultModelOnly()
    {
        // Arrange
        var router = new ThemisDecisionRouter(
            new TestDecisionInferenceProvider(),
            new DecisionRouterOptions("vendor-model")
            {
                RouteUnspecifiedRequestsToDefaultModel = true
            });

        // Act
        var loaded = router.Preload();

        // Assert
        CollectionAssert.AreEqual(
            new[] { "vendor-model" },
            loaded.Select(agent => agent.Model).ToArray());
    }

    [TestMethod]
    public void Route_WithExplicitModel_WinsOverTaskAndLanguage()
    {
        // Arrange
        var router = new ThemisDecisionRouter(new TestDecisionInferenceProvider());
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement("Привет"),
            "What decision should be made about this message?",
            new Dictionary<string, QuestionDefinition>(),
            "multi",
            "typed_decisions",
            "en");

        // Act
        var result = router.Route(request);

        // Assert
        Assert.AreEqual("multilingual", result.Model);
    }

    [TestMethod]
    public void Route_WhenAutoDetectionQuestionsExactlyMatchKnownWorkflow_SelectsThatWorkflow()
    {
        // Arrange
        var router = new ThemisDecisionRouter(
            new TestDecisionInferenceProvider(),
            new DecisionRouterOptions(AutoTaskDetection: true));
        var questionIds = new[]
        {
            "discrepancy_severity",
            "disposition",
            "duplicate",
            "matches_order",
            "urgency"
        };
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { invoice = "INV-001" }),
            "How should this invoice be handled?",
            questionIds.ToDictionary(
                static id => id,
                static _ => new QuestionDefinition(QuestionType.Choice, "Select an answer.")));

        // Act
        var result = router.Route(request);

        // Assert
        Assert.AreEqual("themis", result.Model);
        Assert.AreEqual("invoice_processing", result.Workflow);
        Assert.AreEqual("exact typed-workflow detection: invoice_processing", result.Reason);
    }

    [TestMethod]
    public void Route_WhenAutoDetectionQuestionsDoNotExactlyMatchKnownWorkflow_UsesLanguageRoute()
    {
        // Arrange
        var router = new ThemisDecisionRouter(
            new TestDecisionInferenceProvider(),
            new DecisionRouterOptions(AutoTaskDetection: true));
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { invoice = "INV-001" }),
            "How should this invoice be handled?",
            new Dictionary<string, QuestionDefinition>
            {
                ["discrepancy_severity"] = new(QuestionType.Choice, "Select severity."),
                ["disposition"] = new(QuestionType.Choice, "Select disposition."),
                ["duplicate"] = new(QuestionType.Choice, "Is it a duplicate?"),
                ["matches_order"] = new(QuestionType.Choice, "Does it match?"),
                ["urgency"] = new(QuestionType.Choice, "Select urgency."),
                ["additional_question"] = new(QuestionType.Choice, "Additional question.")
            },
            lang: "en");

        // Act
        var result = router.Route(request);

        // Assert
        Assert.AreEqual("english", result.Model);
        Assert.AreEqual("explicit language", result.Reason);
        Assert.IsNull(result.Workflow);
    }

    [TestMethod]
    public async Task Load_WhenRequestedConcurrently_ReturnsOneCachedAgent()
    {
        // Arrange
        var router = new ThemisDecisionRouter(
            new TestDecisionInferenceProvider(),
            new DecisionRouterOptions(MaxLoaded: 4));

        // Act
        var agents = await Task.WhenAll(
            Enumerable.Range(0, 64)
                .Select(_ => Task.Run(() => router.Load("english"))));

        // Assert
        Assert.IsTrue(agents.All(agent => ReferenceEquals(agents[0], agent)));
        CollectionAssert.AreEqual(new[] { "english" }, router.Loaded.ToArray());
    }

    [TestMethod]
    public async Task PredictBatchAsync_WhenConcurrencyIsConfigured_PreservesOrderAndRespectsLimit()
    {
        // Arrange
        var activeCalls = 0;
        var maximumActiveCalls = 0;
        var provider = new BatchTestDecisionInferenceProvider(async (request, model, cancellationToken) =>
        {
            var active = Interlocked.Increment(ref activeCalls);
            UpdateMaximum(ref maximumActiveCalls, active);
            try
            {
                var input = request.State.GetInt32();
                await Task.Delay((4 - input) * 10, cancellationToken);
                return CreateResponse(input.ToString());
            }
            finally
            {
                Interlocked.Decrement(ref activeCalls);
            }
        });
        var router = new ThemisDecisionRouter(provider);
        var requests = Enumerable.Range(1, 4).Select(CreateRequest).ToArray();

        // Act
        var results = await router.PredictBatchAsync(requests, maxConcurrency: 2, CancellationToken.None);

        // Assert
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, results.Select(result => result.Index).ToArray());
        CollectionAssert.AreEqual(
            new[] { "1", "2", "3", "4" },
            results.Select(result => result.Response?.Model).ToArray());
        Assert.AreEqual(2, maximumActiveCalls);
        Assert.IsTrue(results.All(static result => result.IsSuccess));
    }

    [TestMethod]
    public async Task PredictRoutedBatchAsync_WhenRequestsSelectDifferentProviders_UsesEachProviderInOrder()
    {
        // Arrange
        var unkeyedProvider = new BatchTestDecisionInferenceProvider(
            (_, model, _) => Task.FromResult(CreateProviderResponse(model, 1)));
        var keyedProvider = new BatchTestDecisionInferenceProvider(
            (_, model, _) => Task.FromResult(CreateProviderResponse(model, 2)));
        var services = new ServiceCollection();
        services.AddSingleton<IDecisionInferenceProvider>(unkeyedProvider);
        services.AddThemisKeyedDecisionInferenceProvider("secondary", _ => keyedProvider);
        services.AddThemisDecisionRouter(new DecisionRouterOptions("batch-model", MaxLoaded: 2)
        {
            RouteUnspecifiedRequestsToDefaultModel = true
        });
        using var serviceProvider = services.BuildServiceProvider();
        var router = serviceProvider.GetRequiredService<ThemisDecisionRouter>();
        RouteRequest[] requests =
        [
            new(CreateRequest(1)),
            new(CreateRequest(2), "secondary")
        ];

        // Act
        var results = await router.PredictRoutedBatchAsync(requests, maxConcurrency: 2, CancellationToken.None);

        // Assert
        CollectionAssert.AreEqual(new[] { 0, 1 }, results.Select(result => result.Index).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, results.Select(result => result.Response?.Usage.InputTokens).ToArray());
        Assert.IsNull(results[0].Routing.ProviderKey);
        Assert.AreEqual("secondary", results[1].Routing.ProviderKey);
    }

    [TestMethod]
    public async Task PredictBatchAsync_WhenConcurrencyIsOmitted_UsesOneActiveCall()
    {
        // Arrange
        var activeCalls = 0;
        var maximumActiveCalls = 0;
        var provider = new BatchTestDecisionInferenceProvider(async (request, model, cancellationToken) =>
        {
            var active = Interlocked.Increment(ref activeCalls);
            UpdateMaximum(ref maximumActiveCalls, active);
            try
            {
                await Task.Delay(10, cancellationToken);
                return CreateResponse(request.State.GetInt32().ToString());
            }
            finally
            {
                Interlocked.Decrement(ref activeCalls);
            }
        });
        var router = new ThemisDecisionRouter(provider);
        var requests = Enumerable.Range(1, 3).Select(CreateRequest).ToArray();

        // Act
        var results = await router.PredictBatchAsync(requests, cancellationToken: CancellationToken.None);

        // Assert
        Assert.AreEqual(1, maximumActiveCalls);
        Assert.HasCount(requests.Length, results);
    }

    [TestMethod]
    public async Task PredictBatchAsync_WhenOneInferenceFails_ReturnsErrorForThatItem()
    {
        // Arrange
        var provider = new BatchTestDecisionInferenceProvider((request, model, _) =>
        {
            if (request.State.GetInt32() == 2)
                throw new InvalidOperationException("request-specific failure");
            return Task.FromResult(CreateResponse(request.State.GetInt32().ToString()));
        });
        var router = new ThemisDecisionRouter(provider);

        // Act
        var results = await router.PredictBatchAsync(
            Enumerable.Range(1, 3).Select(CreateRequest).ToArray(),
            maxConcurrency: 2,
            CancellationToken.None);

        // Assert
        Assert.IsTrue(results[0].IsSuccess);
        Assert.IsInstanceOfType<InvalidOperationException>(results[1].Error);
        Assert.AreEqual("request-specific failure", results[1].Error?.Message);
        Assert.IsTrue(results[2].IsSuccess);
    }

    [TestMethod]
    public async Task PredictBatchAsync_WhenInferenceFails_EmitsStructuredErrorLog()
    {
        // Arrange
        var provider = new BatchTestDecisionInferenceProvider(
            (_, _, _) => throw new InvalidOperationException("request-specific failure"));
        var logger = new RecordingLogger<ThemisDecisionRouter>();
        var router = new ThemisDecisionRouter(provider, logger: logger);

        // Act
        var results = await router.PredictBatchAsync(
            [CreateRequest(1)],
            cancellationToken: CancellationToken.None);

        // Assert
        Assert.IsFalse(results[0].IsSuccess);
        var entry = logger.Entries.Single(entry => entry.Level == LogLevel.Error);
        Assert.AreEqual(LogLevel.Error, entry.Level);
        Assert.AreEqual("Decision batch item 0 failed for model batch-model", entry.Message);
        Assert.IsInstanceOfType<InvalidOperationException>(entry.Exception);
    }

    [TestMethod]
    public async Task PredictBatchAsync_WhenSharedProviderInitializationFails_ThrowsBeforeInference()
    {
        // Arrange
        var provider = new BatchTestDecisionInferenceProvider(
            (_, _, _) => Task.FromResult(CreateResponse("unused")),
            new InvalidOperationException("shared initialization failed"));
        var router = new ThemisDecisionRouter(provider);

        // Act
        Func<Task> act = () => router.PredictBatchAsync(
            [CreateRequest(1), CreateRequest(2)],
            cancellationToken: CancellationToken.None);

        // Assert
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(act);
        Assert.AreEqual("shared initialization failed", exception.Message);
        Assert.AreEqual(1, provider.PreparationCount);
    }

    [TestMethod]
    public async Task PredictBatchAsync_WhenCancellationIsRequested_ThrowsOperationCanceledException()
    {
        // Arrange
        var router = new ThemisDecisionRouter(new BatchTestDecisionInferenceProvider(
            async (_, model, cancellationToken) =>
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return CreateResponse("unused");
            }));
        using var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();

        // Act
        Func<Task> act = () => router.PredictBatchAsync(
            [CreateRequest(1)],
            cancellationToken: cancellationTokenSource.Token);

        // Assert
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(act);
    }

    [TestMethod]
    public async Task PredictBatchAsync_WhenConcurrencyIsNotPositive_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var router = new ThemisDecisionRouter(new TestDecisionInferenceProvider());

        // Act
        Func<Task> act = () => router.PredictBatchAsync([CreateRequest(1)], maxConcurrency: 0);

        // Assert
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(act);
    }

    private static DecisionRequest CreateRequest(int value) =>
        new(
            JsonSerializer.SerializeToElement(value),
            "What is the correct action?",
            new Dictionary<string, QuestionDefinition>(),
            model: "batch-model");

    private static DecisionResponse CreateResponse(string responseModel) =>
        new(new Dictionary<string, DecisionAnswer>(), responseModel, new(0, 0));

    private static DecisionResponse CreateProviderResponse(string responseModel, int inputTokens) =>
        new(new Dictionary<string, DecisionAnswer>(), responseModel, new(inputTokens, 0));

    private static void UpdateMaximum(ref int maximum, int candidate)
    {
        int current;
        do
        {
            current = Volatile.Read(ref maximum);
            if (candidate <= current)
                return;
        }
        while (Interlocked.CompareExchange(ref maximum, candidate, current) != current);
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<LogEntry> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        void ILogger.Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add(new LogEntry(logLevel, formatter(state, exception), exception));
    }

    private sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);
}
