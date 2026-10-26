using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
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
    private const int BatchQuestionCount = 50;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("OllamaSystemOneIntegration")]
    public async Task InferAsync_WhenConfiguredModelSupportsSystemOne_ReturnsTypedChoiceAnswer()
    {
        using var serviceProvider = CreateServiceProvider();
        var model = GetModel();
        if (!await EnsureModelAvailableAsync(model))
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
        if (!await EnsureModelAvailableAsync(model))
            return;

        var provider = serviceProvider.GetRequiredService<IDecisionInferenceProvider>();
        var request = CreateQuestionBatchRequest();
        var response = await provider.InferAsync(request, model, CancellationToken.None);

        Assert.AreEqual(BatchQuestionCount, response.Answers.Count);
        CollectionAssert.AreEquivalent(request.Questions.Keys.ToArray(), response.Answers.Keys.ToArray());
        foreach (var answer in response.Answers.Values)
            Assert.IsInstanceOfType<NoulAnswer>(answer);

        TestContext.WriteLine(FormattableString.Invariant(
            $"endpoint={OllamaEndpoint},model={model},questions={request.Questions.Count},input_tokens={response.Usage.InputTokens},output_tokens={response.Usage.OutputTokens}"));
    }

    private async Task<bool> EnsureModelAvailableAsync(string model)
    {
        IReadOnlyList<string> models;
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(OllamaEndpoint) };
            using var response = await client.GetAsync("api/tags", CancellationToken.None);
            response.EnsureSuccessStatusCode();
            await using var content = await response.Content.ReadAsStreamAsync(CancellationToken.None);
            using var document = await JsonDocument.ParseAsync(content, cancellationToken: CancellationToken.None);
            var names = document.RootElement.GetProperty("models")
                .EnumerateArray()
                .Select(static item => item.GetProperty("name").GetString())
                .ToArray();
            if (names.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("The Ollama model catalog contained a model without a name.");

            models = names.OfType<string>().ToArray();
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

}
