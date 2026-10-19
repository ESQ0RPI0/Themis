using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.Inference.Models;
using Themis.Inference.Ollama.Extensions;

namespace Themis.Tests;

[TestClass]
[TestCategory("OllamaIntegration")]
[DoNotParallelize]
public sealed class OllamaSystemOneIntegrationTests
{
    private const string OllamaEndpoint = "http://localhost:11434/";
    private const string DefaultModel = "laya:latest";
    private const string ModelEnvironmentVariable = "THEMIS_OLLAMA_SYSTEM_ONE_MODEL";
    private const int WarmupCount = 1;
    private const int PerformanceIterationCount = 50;
    private const int BatchQuestionCount = 50;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("OllamaSystemOneIntegration")]
    public async Task InferAsync_WhenConfiguredModelSupportsSystemOne_ReturnsTypedChoiceAnswer()
    {
        using var serviceProvider = CreateServiceProvider();
        var model = GetModel();
        if (!await EnsureModelAvailableAsync(serviceProvider, model))
            return;

        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();
        DecisionResponse response;
        try
        {
            response = await provider.InferAsync(CreateChoiceRequest(), model, CancellationToken.None);
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail(
                $"Ollama System One inference failed for '{model}'. Confirm the model supports System One: {exception.Message}");
            throw;
        }

        var answer = AssertChoiceAnswer(response);
        TestContext.WriteLine(
            $"endpoint={OllamaEndpoint},model={model},response_model={response.Model},choice={answer.Choice},input_tokens={response.Usage.InputTokens},output_tokens={response.Usage.OutputTokens}");
    }

    [TestMethod]
    [TestCategory("OllamaSystemOneIntegration")]
    public async Task InferAsync_WhenFiftyQuestionsAreSubmitted_ReturnsFiftyNoulAnswers()
    {
        using var serviceProvider = CreateServiceProvider();
        var model = GetModel();
        if (!await EnsureModelAvailableAsync(serviceProvider, model))
            return;

        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();
        var request = CreateQuestionBatchRequest();
        var stopwatch = Stopwatch.StartNew();
        var response = await provider.InferAsync(request, model, CancellationToken.None);
        stopwatch.Stop();

        Assert.AreEqual(BatchQuestionCount, response.Answers.Count);
        CollectionAssert.AreEquivalent(request.Questions.Keys.ToArray(), response.Answers.Keys.ToArray());
        foreach (var answer in response.Answers.Values)
            Assert.IsInstanceOfType<NoulAnswer>(answer);

        TestContext.WriteLine(FormattableString.Invariant(
            $"endpoint={OllamaEndpoint},model={model},questions={request.Questions.Count},single_request_elapsed_ms={stopwatch.Elapsed.TotalMilliseconds:F3},input_tokens={response.Usage.InputTokens},output_tokens={response.Usage.OutputTokens}"));
    }

    [TestMethod]
    [TestCategory("OllamaSystemOnePerformance")]
    public async Task InferAsync_WhenPerformanceIsMeasured_ReportsLatencyAndThroughput()
    {
        using var serviceProvider = CreateServiceProvider();
        var model = GetModel();
        if (!await EnsureModelAvailableAsync(serviceProvider, model))
            return;

        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();
        var request = CreateChoiceRequest();
        var warmupStopwatch = Stopwatch.StartNew();
        var warmupResponse = await provider.InferAsync(request, model, CancellationToken.None);
        warmupStopwatch.Stop();
        AssertChoiceAnswer(warmupResponse);
        TestContext.WriteLine(FormattableString.Invariant(
            $"warmup_count={WarmupCount},warmup_latency_ms={warmupStopwatch.Elapsed.TotalMilliseconds:F3}"));

        var latencies = new double[PerformanceIterationCount];
        long totalInputTokens = 0;
        long totalOutputTokens = 0;
        var measuredStopwatch = Stopwatch.StartNew();
        for (var iteration = 0; iteration < PerformanceIterationCount; iteration++)
        {
            var stopwatch = Stopwatch.StartNew();
            var response = await provider.InferAsync(request, model, CancellationToken.None);
            stopwatch.Stop();
            AssertChoiceAnswer(response);
            latencies[iteration] = stopwatch.Elapsed.TotalMilliseconds;
            totalInputTokens += response.Usage.InputTokens;
            totalOutputTokens += response.Usage.OutputTokens ?? 0;
        }

        measuredStopwatch.Stop();
        var sortedLatencies = latencies.Order().ToArray();
        TestContext.WriteLine(FormattableString.Invariant(
            $"endpoint={OllamaEndpoint},model={model},iterations={PerformanceIterationCount},total_elapsed_ms={measuredStopwatch.Elapsed.TotalMilliseconds:F3},requests_per_second={PerformanceIterationCount / measuredStopwatch.Elapsed.TotalSeconds:F3}"));
        TestContext.WriteLine(FormattableString.Invariant(
            $"latency_ms_min={sortedLatencies[0]:F3},mean={latencies.Average():F3},p50={Percentile(sortedLatencies, 0.50):F3},p95={Percentile(sortedLatencies, 0.95):F3},max={sortedLatencies[^1]:F3}"));
        TestContext.WriteLine(
            $"total_input_tokens={totalInputTokens},total_output_tokens={totalOutputTokens}");
    }

    private async Task<bool> EnsureModelAvailableAsync(IServiceProvider serviceProvider, string model)
    {
        IReadOnlyList<string> models;
        try
        {
            models = await serviceProvider
                .GetRequiredService<IOllamaModelCatalog>()
                .ListModelsAsync(CancellationToken.None);
        }
        catch (HttpRequestException exception) when (exception.StatusCode is null)
        {
            Assert.Inconclusive($"Ollama is not reachable at {OllamaEndpoint}: {exception.Message}");
            return false;
        }

        if (models.Contains(model, StringComparer.Ordinal))
            return true;

        Assert.Inconclusive(
            $"Ollama is reachable, but model '{model}' is not installed. Available models: {string.Join(", ", models)}");
        return false;
    }

    private static ServiceProvider CreateServiceProvider()
    {
        var endpoint = new Uri(OllamaEndpoint);
        var services = new ServiceCollection();
        services.AddThemisOllamaChat(options => options.Endpoint = endpoint);
        services.AddThemisOllamaSystemOneDecisionInference(options => options.Endpoint = endpoint);
        return services.BuildServiceProvider();
    }

    private static string GetModel()
    {
        var configuredModel = Environment.GetEnvironmentVariable(ModelEnvironmentVariable);
        return string.IsNullOrWhiteSpace(configuredModel) ? DefaultModel : configuredModel;
    }

    private static DecisionRequest CreateChoiceRequest() =>
        new(
            JsonSerializer.SerializeToElement(new
            {
                customer = "Mina",
                preferredContact = "email",
                request = "Please send the account update by email."
            }),
            "Choose the appropriate contact channel.",
            new Dictionary<string, QuestionDefinition>
            {
                ["channel"] = new(
                    QuestionType.Choice,
                    "Which channel should be used?",
                    JsonSerializer.SerializeToElement(new Dictionary<string, string>
                    {
                        ["email"] = "Send the update by email.",
                        ["phone"] = "Call the customer with the update."
                    }))
            });

    private static DecisionRequest CreateQuestionBatchRequest() =>
        new(
            JsonSerializer.SerializeToElement(new
            {
                text = string.Join(
                    ", ",
                    Enumerable.Range(1, BatchQuestionCount)
                        .Select(static index => $"batch-{index:D2}"))
            }),
            "Check the record for each requested tag.",
            Enumerable.Range(1, BatchQuestionCount)
                .ToDictionary(
                    static index => $"tag-{index:D2}",
                    static index => new QuestionDefinition(
                        QuestionType.Noul,
                        $"Does the record contain tag batch-{index:D2}?",
                        default),
                    StringComparer.Ordinal));

    private static ChoiceAnswer AssertChoiceAnswer(DecisionResponse response)
    {
        Assert.IsTrue(response.Answers.TryGetValue("channel", out var decisionAnswer));
        Assert.IsInstanceOfType<ChoiceAnswer>(decisionAnswer);
        var answer = (ChoiceAnswer)decisionAnswer;
        CollectionAssert.AreEquivalent(new[] { "email", "phone" }, answer.Probabilities.Keys.ToArray());
        Assert.IsTrue(answer.Probabilities.ContainsKey(answer.Choice));
        Assert.IsTrue(double.IsFinite(answer.Confidence) && answer.Confidence is >= 0 and <= 1);
        return answer;
    }

    private static double Percentile(IReadOnlyList<double> sortedSamples, double percentile)
    {
        var index = (int)Math.Ceiling(sortedSamples.Count * percentile) - 1;
        return sortedSamples[index];
    }
}
